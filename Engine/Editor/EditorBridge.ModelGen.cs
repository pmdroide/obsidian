using System;
using System.Collections.Generic;
using System.Linq;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;

namespace Engine.Editor
{
    public sealed partial class EditorBridge
    {
        private ModelPreviewRenderer _preview;
        private bool _previewVisible;

        private ModelPreviewRenderer Preview =>
            _preview ??= _assets?.GraphicsDevice == null ? null
                : new ModelPreviewRenderer(_assets.GraphicsDevice) { Visible = _previewVisible };

        public void EnqueueBuildModelPreview(string specJson, Action<ModelBuildReport> onCompleted,
            IReadOnlyList<string> paintFolders = null, bool painting = false) => _pendingOps.Enqueue(() =>
        {
            ModelBuildReport report = null;
            try
            {
                ModelBuildResult build = ModelBuilder.Build(specJson, painting);
                report = build.Report();
                // A spec with errors leaves the last good model on screen.
                if (build.Ok && Preview != null)
                {
                    ModelDefinition model = build.Meshes.Count == 0 ? null
                        : GeneratedModelFactory.CreateModel(_assets.GraphicsDevice, _assets, build, paintFolders, preview: true);
                    Preview.SetModel(model, build, true);
                }
            }
            catch (Exception ex) { Log("BuildModelPreview threw: " + ex); }
            onCompleted?.Invoke(report);
        });

        public void EnqueuePreviewExistingModel(string modelKey, Action<ModelBuildReport> onCompleted) => _pendingOps.Enqueue(() =>
        {
            ModelBuildReport report = null;
            try
            {
                ModelDefinition model = _assets?.FindModel(modelKey);
                if (model?.Model != null && Preview != null)
                {
                    Preview.SetModel(model, null, false);
                    BoundingBox box = model.BoundingBox;
                    Vector3 size = box.Max - box.Min;
                    int triangles = model.Model.Meshes.Sum(m => m.MeshParts.Sum(p => p.PrimitiveCount));
                    int vertices = model.Model.Meshes.Sum(m => m.MeshParts.Sum(p => p.NumVertices));
                    report = new ModelBuildReport(true, modelKey, triangles, vertices,
                        new ModelBounds(new[] { box.Min.X, box.Min.Y, box.Min.Z }, new[] { box.Max.X, box.Max.Y, box.Max.Z },
                            new[] { size.X, size.Y, size.Z }),
                        Array.Empty<ModelPartReport>(), Array.Empty<string>(), 0,
                        Array.Empty<Recources.SpecDocuments.SpecIssue>(), Array.Empty<string>());
                }
            }
            catch (Exception ex) { Log("PreviewExistingModel threw: " + ex); }
            onCompleted?.Invoke(report);
        });

        public void SetModelPreviewVisible(bool visible) => _pendingOps.Enqueue(() =>
        {
            _previewVisible = visible;
            if (Preview != null) Preview.Visible = visible;
        });

        public void SetModelPreviewCamera(float yawDeg, float pitchDeg, float distanceScale, Vector3 pan = default) =>
            _pendingOps.Enqueue(() => Preview?.SetCamera(yawDeg, pitchDeg, distanceScale, pan));

        public void SetModelPreviewOptions(ModelPreviewOptions options) =>
            _pendingOps.Enqueue(() => Preview?.SetOptions(options));

        public string PickModelPreviewPart(float x, float y) => _preview?.Pick(x, y);

        public void EnqueuePaintBegin(PaintStrokeSettings settings) => _pendingOps.Enqueue(() =>
        {
            try { _preview?.BeginStroke(settings); }
            catch (Exception ex) { Log("PaintBegin threw: " + ex); }
        });

        public void EnqueuePaintMove(float x, float y) => _pendingOps.Enqueue(() =>
        {
            try { _preview?.StrokeTo(x, y); }
            catch (Exception ex) { Log("PaintMove threw: " + ex); }
        });

        public void EnqueuePaintEnd(Action<PaintStrokeResult> onCompleted) => _pendingOps.Enqueue(() =>
        {
            PaintStrokeResult result = null;
            try { result = _preview?.EndStroke(); }
            catch (Exception ex) { Log("PaintEnd threw: " + ex); }
            onCompleted?.Invoke(result);
        });

        public Color? PickModelPreviewColor(float x, float y) => _preview?.PickColor(x, y);

        public Matrix GetModelPreviewViewProjection() => _preview?.GetViewProjection() ?? Matrix.Identity;

        public bool TryGetModelPreviewFrame(ref int lastFrameId, byte[] buffer, out int width, out int height)
        {
            width = height = 0;
            return _preview != null && _preview.TryGetFrame(ref lastFrameId, buffer, out width, out height);
        }

        /// <summary>
        /// Pictures of a spec, a model key, or (both null) the current preview, without changing what the editor shows.
        /// </summary>
        public void EnqueueCaptureModelPreview(string specJson, string modelKey, IReadOnlyList<string> views, int size,
            IReadOnlyList<string> highlight, Action<IReadOnlyList<byte[]>, ModelBuildReport> onCompleted,
            IReadOnlyList<string> paintFolders = null) => _pendingOps.Enqueue(() =>
        {
            var pictures = new List<byte[]>();
            ModelBuildReport report = null;
            ModelPreviewRenderer renderer = null;
            try
            {
                if (_assets?.GraphicsDevice != null)
                {
                    if (specJson != null)
                    {
                        ModelBuildResult build = ModelBuilder.Build(specJson);
                        report = build.Report();
                        if (build.Ok && build.Meshes.Count > 0)
                        {
                            renderer = new ModelPreviewRenderer(_assets.GraphicsDevice);
                            renderer.SetModel(GeneratedModelFactory.CreateModel(_assets.GraphicsDevice, _assets, build,
                                paintFolders, preview: true), build, true);
                        }
                    }
                    else if (modelKey != null)
                    {
                        ModelDefinition model = _assets.FindModel(modelKey);
                        if (model?.Model != null)
                        {
                            renderer = new ModelPreviewRenderer(_assets.GraphicsDevice);
                            renderer.SetModel(model, null, false);
                        }
                    }
                    else renderer = Preview;

                    if (renderer != null)
                        foreach (string view in views ?? new[] { "sheet" })
                            if (renderer.CapturePng(view, size, highlight) is { } png) pictures.Add(png);
                }
            }
            catch (Exception ex) { Log("CaptureModelPreview threw: " + ex); }
            finally
            {
                if (renderer != null && renderer != _preview) renderer.Dispose();
            }
            onCompleted?.Invoke(pictures, report);
        });

        public void EnqueueImportGeneratedModel(string specJson, Action<ModelImportReport> onCompleted,
            IReadOnlyList<string> paintFolders = null) => _pendingOps.Enqueue(() =>
        {
            ModelImportReport result;
            try { result = ImportGeneratedModelNow(specJson, paintFolders); }
            catch (Exception ex)
            {
                Log("ImportGeneratedModel threw: " + ex);
                result = new ModelImportReport(false, null, false, null, ex.Message);
            }
            onCompleted?.Invoke(result);
        });

        private ModelImportReport ImportGeneratedModelNow(string specJson, IReadOnlyList<string> paintFolders)
        {
            if (_assets?.Content == null || _assets.GraphicsDevice == null)
                return new ModelImportReport(false, null, false, null, "The engine is not ready.");
            if (Mode != GameMode.Edit)
                return new ModelImportReport(false, null, false, null, "Stop Play before importing.");

            // Instances of an earlier import are saved first and rebuilt on the new model afterwards, IDs unchanged.
            ModelBuildResult build = ModelBuilder.Build(specJson);
            string root = ContentSourceRoot;
            var instances = new List<(BasicEntity entity, SceneSerialization.BasicEntityRecord record)>();
            if (build.Ok)
            {
                string key = GeneratedModelImporter.ChooseKey(_assets, root, build.Spec.Key, out bool reimport);
                if (reimport && _scene != null && _assets.FindModel(key) is { } old)
                    foreach (BasicEntity entity in _scene.BasicEntities)
                        if (entity.ModelDefinition == old && SceneSerialization.CaptureEntity(entity, _assets) is { } record)
                        {
                            record.Prefab = entity.PrefabPath;
                            instances.Add((entity, record));
                        }
            }

            _importer ??= new AssetImporter(_assets.Content, _assets.GraphicsDevice, _assets);
            ModelImportReport result = GeneratedModelImporter.Import(_assets, _importer, specJson, root, paintFolders);

            foreach (var (entity, record) in instances)
                if (_scene.ReplaceGameObject(entity, record) == null)
                    Log($"ImportGeneratedModel: could not rebuild '{record.Name}' on the new model");
            if (instances.Count > 0)
            {
                KeepSelectionOnReplaced();
                _scene.ActiveScene.IsDirty = true;
            }
            return result;
        }

        public string GetGeneratedModelSpec(string modelKey) => GeneratedModelImporter.ReadSpec(ContentSourceRoot, modelKey);

        /// <summary>Game thread, before the main frame: the preview switches render targets.</summary>
        internal void RenderModelPreview()
        {
            try { _preview?.RenderIfDirty(); }
            catch (Exception ex)
            {
                Log("Model preview failed: " + ex);
                if (_preview != null) _preview.Visible = false;
            }
        }
    }
}
