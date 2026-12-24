using System.Diagnostics;
using System.Globalization;
using Engine.Animation;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace Engine.Renderer.Helper
{
    // Rigging: the test pose, clips, weight colours and the bones, on top of the same preview.
    public sealed partial class ModelPreviewRenderer
    {
        private readonly BonePose _pose = new BonePose();
        private AnimationPlayer _posePlayer;
        private SkinnedMeshInstance _poseSkin;
        private string _clipPath, _clipName;
        private bool _clipPlaying;
        private float _clipTime;
        private readonly Stopwatch _clipClock = new Stopwatch();

        private SkinningData Skeleton => SkinningData.From(_model?.Model);

        /// <summary>Turns bones on top of the bind pose (or the clip), by name. Null or empty clears it.</summary>
        public void SetPose(IReadOnlyDictionary<string, Quaternion> rotations)
        {
            lock (_sync)
            {
                _pose.Load(rotations);
                Pose();
                _dirty = true;
            }
        }

        /// <summary>
        /// Plays a clip on the rig, in place: another model's (content path) or, without a path, the model's own clip of
        /// that name. Both empty stops.
        /// </summary>
        public void SetClip(string contentPath, bool playing, string clipName = null)
        {
            lock (_sync)
            {
                bool other = contentPath != _clipPath || clipName != _clipName;
                _clipPath = string.IsNullOrEmpty(contentPath) ? null : contentPath;
                _clipName = string.IsNullOrEmpty(clipName) ? null : clipName;
                if (other) { _clipTime = 0; _posePlayer = null; }
                _clipPlaying = playing && (_clipPath != null || _clipName != null);
                if (_clipPlaying) _clipClock.Restart(); else _clipClock.Stop();
                Pose();
                _dirty = true;
            }
        }

        /// <summary>Shows the clip at a time without playing it.</summary>
        public void SetClipTime(float seconds)
        {
            lock (_sync)
            {
                _clipTime = Math.Max(0, seconds);
                Pose();
                _dirty = true;
            }
        }

        /// <summary>Solves IK on the model's skeleton (the pose comes with the request, not from what is shown).</summary>
        public Dictionary<string, Quaternion> SolveIk(IkPoseRequest request)
        {
            lock (_sync) return IkPose.Solve(Skeleton, request);
        }

        /// <summary>Where the clip is now.</summary>
        public float ClipTime { get { lock (_sync) return _clipTime; } }

        // The posed skin of the model, only while there is something to pose.
        private void Pose()
        {
            SkinningData skeleton = Skeleton;
            if (skeleton == null || (_pose.IsEmpty && _clipPath == null && _clipName == null))
            {
                ReleasePose();
                return;
            }
            if (_posePlayer == null || !ReferenceEquals(_posePlayer.Skeleton, skeleton))
            {
                ReleasePose();
                _posePlayer = new AnimationPlayer(skeleton) { Overrides = _pose, InPlace = true };
                BindPreviewClip(skeleton);
                _poseSkin = new SkinnedMeshInstance(_graphics, _model.Model);
            }
            _posePlayer.Evaluate(_clipTime);
            if (_poseSkin.HasSkinnedBuffers) _poseSkin.Update(_posePlayer.SkinTransforms);
        }

        private void BindPreviewClip(SkinningData skeleton)
        {
            try
            {
                SkinningData source = skeleton;
                if (_clipPath != null)
                    source = SkinningData.From(Recources.ModelGeneration.GeneratedModelFactory.FindSkeleton(_clipPath)
                                               ?? Globals.content?.Load<Model>(_clipPath));
                if ((_clipPath == null && _clipName == null) || source?.FindClip(_clipName) is not { } clip) return;
                _posePlayer.SetClip(clip, source);
            }
            catch (Exception ex) { global::Engine.Editor.EditorBridge.Log($"ModelGen: clip '{_clipPath}' could not be loaded: {ex.Message}"); }
        }

        // Called before every draw: moves a playing clip on.
        private void Advance()
        {
            if (!_clipPlaying || !Visible || _posePlayer?.Clip == null) return;
            float elapsed = (float)_clipClock.Elapsed.TotalSeconds;
            _clipClock.Restart();
            float duration = _posePlayer.Clip.Duration;
            _clipTime = duration > 0 ? (_clipTime + elapsed) % duration : 0;
            Pose();
            _dirty = true;
        }

        private void ReleasePose()
        {
            _poseSkin?.Dispose();
            _poseSkin = null;
            _posePlayer = null;
        }

        /// <summary>The bones as drawn now (posed), in the model's space; empty for a model without a rig.</summary>
        public IReadOnlyList<RigBone> GetBones()
        {
            lock (_sync)
            {
                if (_build == null || _build.Bones.Count == 0) return Array.Empty<RigBone>();
                if (_posePlayer == null) return _build.Bones.ToList();
                Matrix[] posed = _posePlayer.BoneTransforms;
                return _build.Bones.Select((b, i) => b with
                {
                    Head = posed[i].Translation,
                    Tail = Vector3.Transform(b.Tail - b.Head, posed[i]),
                }).ToList();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  WEIGHTS
        ////////////////////////////////////////////////////////////////////////////////

        private bool ShowsWeights(ModelPreviewOptions options) =>
            options.WeightBone != null && _build != null && _build.Bones.Count > 0;

        // Unlit vertex colours on the posed positions: one bone's weight, or a colour per strongest bone.
        private void DrawWeights(Camera camera, ModelPreviewOptions options)
        {
            int bone = -1;
            for (int i = 0; i < _build.Bones.Count; i++)
                if (_build.Bones[i].Name == options.WeightBone) bone = i;
            _lines.World = Matrix.Identity;
            _lines.View = camera.View;
            _lines.Projection = camera.Projection;
            _graphics.RasterizerState = RasterizerState.CullNone;
            Matrix[] skin = _posePlayer?.SkinTransforms;

            foreach (GenMesh mesh in _build.Meshes)
            {
                if (mesh.BoneIndices == null || mesh.Indices.Length == 0) continue;
                var vertices = new VertexPositionColor[mesh.Positions.Length];
                for (int v = 0; v < vertices.Length; v++)
                {
                    Vector3 position = mesh.Positions[v];
                    if (skin != null)
                    {
                        Vector3 moved = Vector3.Zero;
                        Vector4 w = mesh.BoneWeights[v];
                        if (w.X > 0) moved += Vector3.Transform(position, skin[mesh.BoneIndices[v * 4]]) * w.X;
                        if (w.Y > 0) moved += Vector3.Transform(position, skin[mesh.BoneIndices[v * 4 + 1]]) * w.Y;
                        if (w.Z > 0) moved += Vector3.Transform(position, skin[mesh.BoneIndices[v * 4 + 2]]) * w.Z;
                        if (w.W > 0) moved += Vector3.Transform(position, skin[mesh.BoneIndices[v * 4 + 3]]) * w.W;
                        position = moved;
                    }
                    Color color = bone >= 0 ? Heat(RigWeights.WeightOf(mesh, v, bone)) : BoneColor(RigWeights.Dominant(mesh, v));
                    // A little shading from the normal, so the shape still reads.
                    float light = 0.75f + 0.25f * Math.Max(0, Vector3.Dot(mesh.Normals[v], Vector3.Normalize(new Vector3(0.4f, -0.7f, 0.6f))));
                    vertices[v] = new VertexPositionColor(position, new Color(color.ToVector3() * light));
                }
                foreach (EffectPass pass in _lines.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _graphics.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length,
                        mesh.Indices, 0, mesh.Indices.Length / 3);
                }
            }
        }

        // Dark blue 0, green 0.5, red 1.
        private static Color Heat(float weight) => weight < 0.5f
            ? Color.Lerp(new Color(24, 32, 110), new Color(40, 190, 70), weight * 2)
            : Color.Lerp(new Color(40, 190, 70), new Color(230, 50, 40), weight * 2 - 1);

        private static Color BoneColor(int bone)
        {
            // Golden angle: neighbouring indices get clearly different hues.
            float hue = bone * 0.61803398875f % 1f * 6;
            float x = 1 - MathF.Abs(hue % 2 - 1);
            Vector3 c = (int)hue switch
            {
                0 => new Vector3(1, x, 0), 1 => new Vector3(x, 1, 0), 2 => new Vector3(0, 1, x),
                3 => new Vector3(0, x, 1), 4 => new Vector3(x, 0, 1), _ => new Vector3(1, 0, x),
            };
            return new Color(c * 0.65f + new Vector3(0.25f));
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  PICTURES
        ////////////////////////////////////////////////////////////////////////////////

        // "rig": front and right side by side, the model dimmed with its bones and their names on top.
        private Color[] RigView(int size, ModelPreviewOptions options)
        {
            int width = size / 2;
            var sheet = new Color[size * size];
            var dim = options with { Brightness = 0.5f, Grid = false, Pivot = false };
            string[] views = { "front", "right" };
            for (int i = 0; i < 2; i++)
            {
                Camera camera = Look(_bounds, i == 0 ? 0 : 90, 0, 1.0f, Vector3.Zero, width / (float)size, true);
                Color[] cell = Render(width, size, camera, dim);
                DrawBones(cell, width, size, camera.View * camera.Projection);
                BitmapText.Draw(cell, width, size, 6, 6, views[i], Color.White, size >= 640 ? 2 : 1);
                for (int y = 0; y < size; y++) Array.Copy(cell, y * width, sheet, y * size + i * width, width);
            }
            BitmapText.Fill(sheet, size, size, width - 1, 0, 2, size, new Color(12, 12, 16));
            return sheet;
        }

        private void DrawBones(Color[] pixels, int width, int height, Matrix viewProjection)
        {
            var labels = new List<Rectangle>();
            var bones = GetBones();
            void Line(Vector2 a, Vector2 b, Color color)
            {
                int steps = (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) + 1;
                for (int s = 0; s <= Math.Min(steps, 4000); s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                    int x = (int)p.X, y = (int)p.Y;
                    if (x >= 0 && y >= 0 && x < width && y < height) pixels[y * width + x] = color;
                }
            }
            foreach (RigBone bone in bones)
            {
                if (Project(bone.Head, viewProjection, width, height) is not { } head ||
                    Project(bone.Tail, viewProjection, width, height) is not { } tail) continue;
                Line(head, tail, new Color(255, 214, 120));
                BitmapText.Fill(pixels, width, height, (int)head.X - 2, (int)head.Y - 2, 5, 5, Color.White);
            }
            foreach (RigBone bone in bones)
            {
                if (Project(Vector3.Lerp(bone.Head, bone.Tail, 0.5f), viewProjection, width, height) is not { } middle) continue;
                // The shared prefix says nothing in a picture.
                string name = bone.Name.Substring(bone.Name.IndexOf(':') + 1);
                var label = new Rectangle((int)middle.X + 4, (int)middle.Y - 3, BitmapText.Width(name, 1), 8);
                for (int tries = 0; tries < 8 && labels.Any(l => l.Intersects(label)); tries++) label.Y += 9;
                labels.Add(label);
                BitmapText.Draw(pixels, width, height, label.X, label.Y, name, Color.White, 1);
            }
        }

        // "clip:Name": six moments in one picture, with their times; "clip:Name@0.4": that moment. Null for no such clip.
        private Color[] ClipView(string request, int size, ModelPreviewOptions options)
        {
            string clipName = request;
            float? at = null;
            int sign = request.LastIndexOf('@');
            if (sign > 0 && float.TryParse(request.Substring(sign + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds))
                (clipName, at) = (request.Substring(0, sign), seconds);
            if (Skeleton?.FindClip(clipName) is not { } clip || clipName.Length == 0) return null;

            float[] times = at is { } one
                ? new[] { Math.Clamp(one, 0, clip.Duration) }
                // A loop's end is its start: leave it out.
                : Enumerable.Range(0, 6).Select(i => clip.Duration * i / 6f).ToArray();
            if (at == null && _build.Spec.Clips.Any(c => !c.Loop && string.Equals(c.Name, clip.Name, StringComparison.OrdinalIgnoreCase)))
                times = Enumerable.Range(0, 6).Select(i => clip.Duration * i / 5f).ToArray();

            var (path, name, time) = (_clipPath, _clipName, _clipTime);
            BoundingBox rest = _bounds;
            void Show(float moment)
            {
                (_clipPath, _clipName, _clipTime) = (null, clip.Name, moment);
                _posePlayer = null;
                Pose();
            }
            // One framing for all moments, around everything they cover.
            foreach (float moment in times)
            {
                Show(moment);
                _bounds = BoundingBox.CreateMerged(_bounds,
                    BoundingBox.CreateFromPoints(GetBones().SelectMany(b => new[] { b.Head, b.Tail })));
            }

            int width = at == null ? size / 3 : size, height = at == null ? size / 2 : size;
            var sheet = new Color[size * size];
            Array.Fill(sheet, new Color(12, 12, 16));
            for (int i = 0; i < times.Length; i++)
            {
                Show(times[i]);
                Camera camera = Look(_bounds, 25, 12, 1.0f, Vector3.Zero, width / (float)height, true);
                Color[] cell = Render(width, height, camera, options);
                BitmapText.Draw(cell, width, height, 6, 6, times[i].ToString("0.00", CultureInfo.InvariantCulture) + " s", Color.White, size >= 640 ? 2 : 1);
                int column = at == null ? i % 3 : 0, row = at == null ? i / 3 : 0;
                for (int y = 0; y < height; y++) Array.Copy(cell, y * width, sheet, (row * height + y) * size + column * width, width);
            }
            _bounds = rest;
            (_clipPath, _clipName, _clipTime, _posePlayer) = (path, name, time, null);
            Pose();
            return sheet;
        }

        // "bend": every bone but the root turned 35 degrees, which shows bad weights at a glance.
        private Color[] BendView(int size, ModelPreviewOptions options)
        {
            var saved = _pose.ToRecord();
            var (path, name, time) = (_clipPath, _clipName, _clipTime);
            var bend = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathHelper.ToRadians(35));
            (_clipPath, _clipName, _posePlayer) = (null, null, null);
            _pose.Load(_build.Bones.Where(b => b.Parent >= 0).ToDictionary(b => b.Name, _ => bend));
            Pose();
            // Framed around what the bent figure covers.
            BoundingBox rest = _bounds;
            var bones = GetBones();
            _bounds = BoundingBox.CreateMerged(rest, BoundingBox.CreateFromPoints(bones.SelectMany(b => new[] { b.Head, b.Tail })));
            Color[] pixels = View("iso", size, options with { Brightness = 1 }, labels: false);
            _bounds = rest;
            _pose.Load(saved);
            (_clipPath, _clipName, _clipTime, _posePlayer) = (path, name, time, null);
            Pose();
            return pixels;
        }
    }
}
