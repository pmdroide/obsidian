using Engine.Animation;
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
                var (build, rig) = BuildText(specJson, painting);
                report = build.Report();
                // A spec with errors leaves the last good model on screen.
                if (build.Ok && Preview != null)
                {
                    ModelDefinition model = build.Meshes.Count == 0 ? null : PreviewModel(build, rig, paintFolders);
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

        public void SetModelPreviewPose(IReadOnlyDictionary<string, Quaternion> rotations)
        {
            var copy = rotations == null ? null : new Dictionary<string, Quaternion>(rotations);
            _pendingOps.Enqueue(() =>
            {
                try { Preview?.SetPose(copy); }
                catch (Exception ex) { Log("SetModelPreviewPose threw: " + ex); }
            });
        }

        public void SetModelPreviewClip(string contentPath, bool playing, string clipName = null) => _pendingOps.Enqueue(() =>
        {
            try { Preview?.SetClip(contentPath, playing, clipName); }
            catch (Exception ex) { Log("SetModelPreviewClip threw: " + ex); }
        });

        public void SetModelPreviewClipTime(float seconds) => _pendingOps.Enqueue(() =>
        {
            try { Preview?.SetClipTime(seconds); }
            catch (Exception ex) { Log("SetModelPreviewClipTime threw: " + ex); }
        });

        public void EnqueuePoseIk(IkPoseRequest request, Action<IReadOnlyDictionary<string, Quaternion>> onCompleted) =>
            _pendingOps.Enqueue(() =>
            {
                IReadOnlyDictionary<string, Quaternion> turns = new Dictionary<string, Quaternion>();
                try { turns = Preview?.SolveIk(request) ?? turns; }
                catch (Exception ex) { Log("PoseIk threw: " + ex); }
                onCompleted?.Invoke(turns);
            });

        public IReadOnlyList<RigBone> GetModelPreviewBones() => _preview?.GetBones() ?? Array.Empty<RigBone>();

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
                        var (build, rig) = BuildText(specJson, false);
                        report = build.Report();
                        if (build.Ok && build.Meshes.Count > 0)
                        {
                            renderer = new ModelPreviewRenderer(_assets.GraphicsDevice);
                            renderer.SetModel(PreviewModel(build, rig, paintFolders), build, true);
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

        // An .omodel builds itself; a .rig builds on the imported model it names.
        private (ModelBuildResult, ImportedModel) BuildText(string json, bool painting)
        {
            if (!RigFile.IsRigFile(json)) return (ModelBuilder.Build(json, painting), null);
            string key = Recources.SpecDocuments.SpecDocument.Str(Recources.SpecDocuments.SpecDocument.Parse(json), "model");
            if (_assets.ImportedSource(key) is { } source) return (RigFile.Build(json, source), source);
            var missing = new ModelBuildResult { Spec = new ModelSpec { Key = key } };
            missing.Errors.Add(new Recources.SpecDocuments.SpecIssue("model", "no imported model '" + key + "'"));
            return (missing, null);
        }

        private ModelDefinition PreviewModel(ModelBuildResult build, ImportedModel rig, IReadOnlyList<string> paintFolders) =>
            rig != null ? GeneratedModelFactory.CreateImported(_assets.GraphicsDevice, rig, build)
                : GeneratedModelFactory.CreateModel(_assets.GraphicsDevice, _assets, build, paintFolders, preview: true);

        public void EnqueueReadImportedModel(string modelKey, Action<ImportedModel> onCompleted) => _pendingOps.Enqueue(() =>
        {
            ImportedModel source = null;
            try { source = _assets?.ImportedSource(modelKey); }
            catch (Exception ex) { Log("ReadImportedModel failed: " + ex); }
            onCompleted?.Invoke(source);
        });

        public void EnqueueCountInstances(string modelKey, Action<int> onCompleted) => _pendingOps.Enqueue(() =>
        {
            ModelDefinition model = _assets?.FindModel(modelKey);
            onCompleted?.Invoke(model == null || _scene == null ? 0 : _scene.BasicEntities.Count(e => e.ModelDefinition == model));
        });

        public string GetRigFile(string modelKey)
        {
            if (string.IsNullOrEmpty(modelKey) || modelKey.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string path = Path.Combine(GeneratedModelImporter.SourceFolder(ContentSourceRoot, modelKey), modelKey + RigFile.Extension);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        // Instances of a model, as they would be saved, so they can be rebuilt on a new one with the same IDs.
        private List<(BasicEntity entity, SceneSerialization.BasicEntityRecord record)> CaptureInstances(ModelDefinition model)
        {
            var instances = new List<(BasicEntity, SceneSerialization.BasicEntityRecord)>();
            if (_scene != null && model != null)
                foreach (BasicEntity entity in _scene.BasicEntities)
                    if (entity.ModelDefinition == model && SceneSerialization.CaptureEntity(entity, _assets) is { } record)
                    {
                        record.Prefab = entity.PrefabPath;
                        instances.Add((entity, record));
                    }
            return instances;
        }

        private void RebuildInstances(List<(BasicEntity entity, SceneSerialization.BasicEntityRecord record)> instances)
        {
            foreach (var (entity, record) in instances)
                if (_scene.ReplaceGameObject(entity, record) == null)
                    Log($"ModelGen: could not rebuild '{record.Name}' on the new model");
            if (instances.Count == 0) return;
            KeepSelectionOnReplaced();
            _scene.ActiveScene.IsDirty = true;
        }

        // A newer file for a rigged model replaces it under its own key, so the rig and the placed instances stay.
        // Without a .rig an import under a taken key is a second model, as before.
        private string ImportModelNow(string sourceFilePath, string requestedKey)
        {
            string key = AssetImporter.SanitiseKey(requestedKey);
            ModelDefinition old = GetRigFile(key) == null ? null : _assets.FindModel(key);
            if (old == null) return _importer.ImportFbx(sourceFilePath, requestedKey, out _);

            var instances = CaptureInstances(old);
            _assets.UnregisterModel(key);
            _assets.Content.UnloadAsset($"GameObjects/Models/{key}/{key}");
            string imported = _importer.ImportFbx(sourceFilePath, requestedKey, out _);
            RebuildInstances(instances);
            return imported;
        }

        // Writes the .rig beside the import and swaps the model live.
        private ModelImportReport SaveRigNow(string json)
        {
            var (build, source) = BuildText(json, false);
            ModelBuildReport report = build.Report();
            if (!build.Ok || source == null)
                return new ModelImportReport(false, null, false, report, build.Errors.FirstOrDefault()?.Message ?? "The rig has errors.");

            string key = source.Key;
            string relative = Path.Combine("GameObjects", "Models", key, key + RigFile.Extension);
            foreach (string root in new[] { ContentSourceRoot, Path.Combine(AppContext.BaseDirectory, _assets.Content.RootDirectory) })
            {
                string path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                ObjWriter.WriteAtomic(path, json);
            }
            var instances = CaptureInstances(_assets.FindModel(key));
            ModelDefinition replaced = _assets.ApplyRig(key);
            RebuildInstances(instances);
            GeneratedModelFactory.Dispose(replaced);
            return new ModelImportReport(true, key, true, report, null);
        }

        private ModelImportReport ImportGeneratedModelNow(string specJson, IReadOnlyList<string> paintFolders)
        {
            if (_assets?.Content == null || _assets.GraphicsDevice == null)
                return new ModelImportReport(false, null, false, null, "The engine is not ready.");
            if (Mode != GameMode.Edit)
                return new ModelImportReport(false, null, false, null, "Stop Play before importing.");
            if (RigFile.IsRigFile(specJson)) return SaveRigNow(specJson);

            // Instances of an earlier import are saved first and rebuilt on the new model afterwards, IDs unchanged.
            ModelBuildResult build = ModelBuilder.Build(specJson);
            string root = ContentSourceRoot;
            var instances = new List<(BasicEntity entity, SceneSerialization.BasicEntityRecord record)>();
            ModelDefinition replaced = null;
            if (build.Ok)
            {
                string key = GeneratedModelImporter.ChooseKey(_assets, root, build.Spec.Key, out bool reimport);
                if (reimport) replaced = _assets.FindModel(key);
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
            // Only now that nothing draws it: the buffers of an earlier rigged build.
            if (result.Ok) GeneratedModelFactory.Dispose(replaced);
            return result;
        }

        public void EnqueueReimportWithSkeleton(string modelKey) => _pendingOps.Enqueue(() =>
        {
            if (_assets?.Content == null || _scene == null) return;
            if (Mode != GameMode.Edit)
            {
                Log("Stop Play before re-importing.");
                return;
            }
            try
            {
                // As for a generated model: instances are saved first and rebuilt on the new one, IDs unchanged.
                var instances = new List<(BasicEntity entity, SceneSerialization.BasicEntityRecord record)>();
                if (_assets.FindModel(modelKey) is { } old)
                    foreach (BasicEntity entity in _scene.BasicEntities)
                        if (entity.ModelDefinition == old && SceneSerialization.CaptureEntity(entity, _assets) is { } record)
                        {
                            record.Prefab = entity.PrefabPath;
                            instances.Add((entity, record));
                        }
                _importer ??= new AssetImporter(_assets.Content, _assets.GraphicsDevice, _assets);
                if (!_importer.ReimportWithSkeleton(modelKey, out string error))
                {
                    Log("Re-import with Skeleton: " + error);
                    return;
                }
                foreach (var (entity, record) in instances)
                    if (_scene.ReplaceGameObject(entity, record) == null)
                        Log($"Re-import with Skeleton: could not rebuild '{record.Name}' on the new model");
                if (instances.Count > 0)
                {
                    KeepSelectionOnReplaced();
                    _scene.ActiveScene.IsDirty = true;
                }
                Log(_assets.FindModel(modelKey)?.Model?.Tag is global::Engine.Animation.SkinningData skeleton
                    ? $"Re-imported '{modelKey}' with {skeleton.BoneCount} bones and {System.Linq.Enumerable.Count(skeleton.Clips)} clip(s)."
                    : $"Re-imported '{modelKey}': the file has no skeleton.");
            }
            catch (Exception ex)
            {
                Log("Re-import with Skeleton failed: " + ex);
            }
        });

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
