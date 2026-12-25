using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using BoundingBox = Microsoft.Xna.Framework.BoundingBox;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace Engine.Renderer.Helper
{
    /// <summary>
    /// Draws one model to its own render target with plain lit shading, for the Model Editor and the pictures
    /// assistants ask for. Z is up. Game thread only, except <see cref="Pick"/>, <see cref="GetViewProjection"/>
    /// and <see cref="TryGetFrame"/>.
    /// </summary>
    public sealed partial class ModelPreviewRenderer : IDisposable
    {
        public static readonly string[] Views =
            { "front", "back", "left", "right", "top", "iso", "iso_back", "sheet", "texture", "texture_grid", "rig", "bend" };

        private readonly GraphicsDevice _graphics;
        private readonly object _sync = new object();

        private ModelDefinition _model;
        private ModelBuildResult _build;
        private bool _ownsModel;
        private BoundingBox _bounds = new BoundingBox(new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 1));

        private ModelPreviewOptions _options = new ModelPreviewOptions();
        private float _yaw = 35, _pitch = 25, _distance = 1;
        private Vector3 _pan;

        private RenderTarget2D _target;
        private BasicEffect _surface;
        private BasicEffect _lines;
        private RasterizerState _wireframe;
        private byte[] _frame = Array.Empty<byte>();
        private int _frameWidth, _frameHeight, _frameId;
        private bool _dirty = true;

        public ModelPreviewRenderer(GraphicsDevice graphics) => _graphics = graphics;

        /// <summary>Set while something shows the live preview; hidden it only draws for captures.</summary>
        public bool Visible;

        /// <param name="owns">True for a model built in memory, freed when replaced.</param>
        public void SetModel(ModelDefinition model, ModelBuildResult build, bool owns)
        {
            lock (_sync)
            {
                // The posed copy belongs to the old buffers; the pose itself is kept by bone name.
                if (_model != model) ReleasePose();
                if (_ownsModel && _model != null && _model != model) GeneratedModelFactory.Dispose(_model);
                _model = model;
                _build = build;
                _ownsModel = owns;
                ResetPaint();
                // Held while a point is dragged, so the camera does not reframe under the cursor.
                if (!HoldFrame) _bounds = build != null && build.Meshes.Count > 0 ? build.Bounds()
                    : model?.BoundingBox ?? new BoundingBox(new Vector3(-0.5f), new Vector3(0.5f));
                Pose();
                _dirty = true;
            }
        }

        public bool HoldFrame { get; set; }

        public void SetCamera(float yawDegrees, float pitchDegrees, float distanceScale, Vector3 pan = default)
        {
            lock (_sync)
            {
                _yaw = yawDegrees;
                _pitch = Math.Clamp(pitchDegrees, -90, 90);
                _distance = Math.Clamp(distanceScale, 0.05f, 20);
                _pan = pan;
                _dirty = true;
            }
        }

        public void SetOptions(ModelPreviewOptions options)
        {
            lock (_sync)
            {
                _options = options ?? new ModelPreviewOptions();
                _dirty = true;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  CAMERA
        ////////////////////////////////////////////////////////////////////////////////

        private readonly record struct Camera(Matrix View, Matrix Projection, Vector3 Position, Vector3 Right, Vector3 Up);

        private static Camera Look(BoundingBox bounds, float yaw, float pitch, float distance, Vector3 pan,
            float aspect, bool orthographic)
        {
            Vector3 centre = (bounds.Min + bounds.Max) * 0.5f + pan;
            float radius = Math.Max((bounds.Max - bounds.Min).Length() * 0.5f, 0.05f);
            float y = MathHelper.ToRadians(yaw), p = MathHelper.ToRadians(pitch);
            var toCamera = new Vector3(MathF.Sin(y) * MathF.Cos(p), -MathF.Cos(y) * MathF.Cos(p), MathF.Sin(p));
            // Looking straight down, the far side of the model is "up" on screen.
            Vector3 upHint = Math.Abs(pitch) > 89 ? new Vector3(-MathF.Sin(y), MathF.Cos(y), 0) * Math.Sign(pitch) : Vector3.UnitZ;
            Vector3 right = Vector3.Normalize(Vector3.Cross(-toCamera, upHint));
            Vector3 up = Vector3.Cross(right, -toCamera);

            float fov = MathHelper.ToRadians(35);
            float away = orthographic ? radius * 4 : radius / MathF.Sin(fov * 0.5f) * 1.1f * distance;
            Vector3 position = centre + toCamera * away;
            Matrix view = Matrix.CreateLookAt(position, centre, up);
            float near = Math.Max(0.01f, away - radius * 20), far = away + radius * 40 + 50;
            Matrix projection = orthographic
                ? Matrix.CreateOrthographic(radius * 2.3f * distance * Math.Max(1, aspect), radius * 2.3f * distance * Math.Max(1, 1 / aspect), near, far)
                : Matrix.CreatePerspectiveFieldOfView(fov, aspect, Math.Max(0.01f, away * 0.05f), far);
            return new Camera(view, projection, position, right, up);
        }

        private Camera Live() => Look(_bounds, _yaw, _pitch, _distance, _pan,
            Width(_options) / (float)Height(_options), false);

        private static int Width(ModelPreviewOptions o) => Math.Clamp(o.Width, 64, 1536);
        private static int Height(ModelPreviewOptions o) => Math.Clamp(o.Height, 64, 1536);

        /// <summary>World to clip space of the live view, for handles the editor draws over the picture.</summary>
        public Matrix GetViewProjection()
        {
            lock (_sync)
            {
                Camera camera = Live();
                return camera.View * camera.Projection;
            }
        }

        /// <summary>The part under a pixel of the live view, or null for the background.</summary>
        public string Pick(float x, float y)
        {
            lock (_sync)
            {
                if (_build == null) return null;
                Matrix inverse = Matrix.Invert(GetViewProjection());
                Vector3 Unproject(float z)
                {
                    var v = Vector4.Transform(new Vector4(x / Width(_options) * 2 - 1, 1 - y / Height(_options) * 2, z, 1), inverse);
                    return new Vector3(v.X, v.Y, v.Z) / v.W;
                }
                Vector3 origin = Unproject(0);
                var ray = new Ray(origin, Vector3.Normalize(Unproject(1) - origin));

                string hit = null;
                float nearest = float.MaxValue;
                foreach (GenMesh mesh in _build.Meshes)
                {
                    if (ray.Intersects(mesh.Bounds()) == null) continue;
                    for (int t = 0; t < mesh.Indices.Length; t += 3)
                    {
                        if (Intersect(ray, mesh.Positions[mesh.Indices[t]], mesh.Positions[mesh.Indices[t + 1]],
                                mesh.Positions[mesh.Indices[t + 2]], out float distance) && distance < nearest)
                        {
                            nearest = distance;
                            hit = mesh.Part;
                        }
                    }
                }
                return hit;
            }
        }

        private static bool Intersect(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(ray.Direction, e2);
            float determinant = Vector3.Dot(e1, p);
            if (MathF.Abs(determinant) < 1e-9f) return false;
            Vector3 s = ray.Position - a;
            float u = Vector3.Dot(s, p) / determinant;
            if (u < 0 || u > 1) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(ray.Direction, q) / determinant;
            if (v < 0 || u + v > 1) return false;
            distance = Vector3.Dot(e2, q) / determinant;
            return distance > 0;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  DRAWING
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Redraws the live frame when something changed. Call before the main frame is drawn.</summary>
        public void RenderIfDirty()
        {
            lock (_sync)
            {
                Advance();
                // Without a model too: the grid and a reference picture are still something to see.
                if (!_dirty || !Visible) return;
                _dirty = false;
                int width = Width(_options), height = Height(_options);
                Color[] pixels = _options.FlatTexture && _build?.Paint != null
                    ? FlatFrame(width, height) : Render(width, height, Live(), _options);
                if (_frame.Length != width * height * 4) _frame = new byte[width * height * 4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    _frame[i * 4] = pixels[i].B;
                    _frame[i * 4 + 1] = pixels[i].G;
                    _frame[i * 4 + 2] = pixels[i].R;
                    _frame[i * 4 + 3] = 255;
                }
                _frameWidth = width;
                _frameHeight = height;
                _frameId++;
            }
        }

        /// <summary>Copies the newest frame (BGRA) when it is newer than <paramref name="lastFrameId"/>.</summary>
        public bool TryGetFrame(ref int lastFrameId, byte[] buffer, out int width, out int height)
        {
            lock (_sync)
            {
                width = _frameWidth;
                height = _frameHeight;
                if (_frameId == lastFrameId || _frame.Length == 0 || buffer == null || buffer.Length < _frame.Length) return false;
                Buffer.BlockCopy(_frame, 0, buffer, 0, _frame.Length);
                lastFrameId = _frameId;
                return true;
            }
        }

        /// <summary>The views <see cref="CapturePng"/> knows for the model that is loaded.</summary>
        public List<string> ViewNames()
        {
            var names = new List<string> { "sheet", "front", "back", "left", "right", "top", "iso", "iso_back" };
            if (_build is { Bones.Count: > 0 })
            {
                names.Add("rig");
                names.Add("bend");
            }
            if (Skeleton != null) names.AddRange(Skeleton.Clips.Select(c => "clip:" + c.Name));
            if (_build?.Paint != null) names.AddRange(new[] { "texture", "texture_grid" });
            return names;
        }

        /// <summary>A PNG of a named view. "sheet" is front, right, top and iso in one labelled picture.</summary>
        public byte[] CapturePng(string view, int size, IReadOnlyList<string> highlight = null)
        {
            lock (_sync)
            {
                if (_model == null) return null;
                size = Math.Clamp(size, 256, 1024);
                var options = _options with
                {
                    Wireframe = false, Normals = false, Bounds = false, Grid = true, Pivot = true, ScaleFigure = false,
                    References = Array.Empty<ModelReference>(),
                    Highlight = highlight ?? Array.Empty<string>(),
                };
                if (view.StartsWith("clip:", StringComparison.Ordinal))
                    return ClipView(view.Substring(5), size, options with { Highlight = Array.Empty<string>() }) is { } moments
                        ? Encode(moments, size) : null;
                if (view is "rig" or "bend")
                    return _build == null || _build.Bones.Count == 0 ? null
                        : Encode(view == "rig" ? RigView(size, options) : BendView(size, options with { Highlight = Array.Empty<string>() }), size);
                if (view is "texture" or "texture_grid")
                    return _build?.Paint == null ? null : Encode(TextureView(size, view == "texture_grid"), size);
                if (view != "sheet") return ViewNames().Contains(view) ? Encode(View(view, size, options), size) : null;

                int half = size / 2;
                var sheet = new Color[size * size];
                string[] cells = { "front", "right", "top", "iso" };
                // The person for scale beside the front view would shrink a hand-sized prop to a few pixels.
                Vector3 extent = _bounds.Max - _bounds.Min;
                bool figure = Math.Max(extent.X, extent.Z) >= 0.3f;
                for (int i = 0; i < 4; i++)
                {
                    Color[] cell = View(cells[i], half, options with { ScaleFigure = figure && i == 0, Grid = i == 3 });
                    for (int y = 0; y < half; y++)
                        Array.Copy(cell, y * half, sheet, (i / 2 * half + y) * size + i % 2 * half, half);
                }
                BitmapText.Fill(sheet, size, size, half - 1, 0, 2, size, new Color(12, 12, 16));
                BitmapText.Fill(sheet, size, size, 0, half - 1, size, 2, new Color(12, 12, 16));
                return Encode(sheet, size);
            }
        }

        private Color[] View(string view, int size, ModelPreviewOptions options, bool labels = true)
        {
            (float yaw, float pitch, bool orthographic) = view switch
            {
                "front" => (0f, 0f, true),
                "back" => (180f, 0f, true),
                "left" => (-90f, 0f, true),
                "right" => (90f, 0f, true),
                "top" => (0f, 90f, true),
                "iso_back" => (215f, 25f, false),
                _ => (35f, 25f, false),
            };
            BoundingBox framed = _bounds;
            if (options.ScaleFigure)
                framed = BoundingBox.CreateMerged(framed, Figure(out _));
            Camera camera = Look(framed, yaw, pitch, orthographic ? 1.1f : 1, Vector3.Zero, 1, orthographic);
            Color[] pixels = Render(size, size, camera, options);

            int scale = size >= 640 ? 2 : 1;
            Vector3 extent = _bounds.Max - _bounds.Min;
            BitmapText.Draw(pixels, size, size, 6, 6, view, Color.White, scale);
            string measure = view switch
            {
                "front" or "back" => $"W {Metres(extent.X)}  H {Metres(extent.Z)}",
                "left" or "right" => $"D {Metres(extent.Y)}  H {Metres(extent.Z)}",
                "top" => $"W {Metres(extent.X)}  D {Metres(extent.Y)}",
                _ => $"{Metres(extent.X)} X {Metres(extent.Y)} X {Metres(extent.Z)}",
            };
            BitmapText.Draw(pixels, size, size, 6, size - 7 * scale - 6, measure, new Color(255, 214, 120), scale);

            if (!orthographic && labels && _build != null)
            {
                Matrix viewProjection = camera.View * camera.Projection;
                var placed = new List<Rectangle>();
                foreach (GenMesh mesh in _build.Meshes.Take(24))
                {
                    BoundingBox b = mesh.Bounds();
                    Vector2? centre = Project((b.Min + b.Max) * 0.5f, viewProjection, size, size);
                    if (centre == null || (b.Max - b.Min).Length() < extent.Length() * 0.08f) continue;
                    var label = new Rectangle((int)centre.Value.X - BitmapText.Width(mesh.Part, 1) / 2,
                        (int)centre.Value.Y - 3, BitmapText.Width(mesh.Part, 1), 7);
                    // Parts around one centre would print over each other: move down until there is room.
                    for (int tries = 0; tries < 6 && placed.Any(l => l.Intersects(label)); tries++) label.Y += 12;
                    placed.Add(label);
                    BitmapText.Draw(pixels, size, size, label.X, label.Y, mesh.Part, Color.White, 1);
                }
            }
            return pixels;
        }

        // The flat texture with the parts and faces named; "grid" adds pixel lines and each face's size in pixels.
        private Color[] TextureView(int size, bool grid)
        {
            PaintLayout layout = _build.Paint;
            PaintImages images = _build.Textures();
            var pixels = new Color[size * size];
            Array.Fill(pixels, new Color(24, 26, 32));
            float scale = Math.Min((size - 8f) / layout.Width, (size - 8f) / layout.Height);
            if (layout.Texture.Pixel) scale = Math.Max(1, MathF.Floor(scale));
            int width = Math.Min(size, (int)(layout.Width * scale)), height = Math.Min(size, (int)(layout.Height * scale));
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * size + x] = images.Base[Math.Min(layout.Height - 1, (int)(y / scale)) * layout.Width +
                                                       Math.Min(layout.Width - 1, (int)(x / scale))];

            void Blend(int x, int y, Color color, float amount)
            {
                if (x >= 0 && y >= 0 && x < size && y < size) pixels[y * size + x] = Color.Lerp(pixels[y * size + x], color, amount);
            }
            var labels = new List<Rectangle>();
            foreach (PartPaint part in layout.Parts)
                foreach (PaintChart chart in part.Charts)
                {
                    int left = (int)(chart.X * scale), top = (int)(chart.Y * scale);
                    int w = (int)(chart.Width * scale), h = (int)(chart.Height * scale);
                    if (grid)
                    {
                        // A line per pixel where they are big enough to see, else every quarter of the chart.
                        bool every = layout.Texture.Pixel && scale >= 4;
                        int columns = every ? chart.Width : 4, rows = every ? chart.Height : 4;
                        for (int i = 0; i <= columns; i++)
                            for (int y = 0; y <= h; y++)
                                Blend(left + i * w / columns, top + y, Color.White, every && i % 4 != 0 ? 0.12f : 0.4f);
                        // Counted from the bottom, like positions on a face.
                        for (int j = 0; j <= rows; j++)
                            for (int x = 0; x <= w; x++)
                                Blend(left + x, top + h - j * h / rows, Color.White, every && j % 4 != 0 ? 0.12f : 0.4f);
                    }
                    string name = part.Part.Name + " " + chart.Face;
                    if (grid) name += " " + (int)Math.Round(chart.FaceSize.X * layout.Density) + "x" +
                                      (int)Math.Round(chart.FaceSize.Y * layout.Density);
                    var label = new Rectangle(left + 2, top + 2, BitmapText.Width(name, 1), 8);
                    if (label.Width > w || label.Height > h || labels.Any(l => l.Intersects(label))) continue;
                    labels.Add(label);
                    BitmapText.Fill(pixels, size, size, label.X - 1, label.Y - 1, label.Width + 2, label.Height + 1, new Color(12, 12, 16));
                    BitmapText.Draw(pixels, size, size, label.X, label.Y, name, Color.White, 1);
                }
            return pixels;
        }

        private static string Metres(float value) =>
            value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m";

        public static Vector2? Project(Vector3 point, Matrix viewProjection, int width, int height)
        {
            var clip = Vector4.Transform(new Vector4(point, 1), viewProjection);
            if (clip.W <= 1e-5f) return null;
            return new Vector2((clip.X / clip.W * 0.5f + 0.5f) * width, (0.5f - clip.Y / clip.W * 0.5f) * height);
        }

        // Beside the model, where a 1.75 m person would stand.
        private BoundingBox Figure(out float x)
        {
            x = _bounds.Max.X + 0.45f;
            float y = (_bounds.Min.Y + _bounds.Max.Y) * 0.5f;
            return new BoundingBox(new Vector3(x - 0.25f, y, _bounds.Min.Z), new Vector3(x + 0.25f, y, _bounds.Min.Z + 1.75f));
        }

        private byte[] Encode(Color[] pixels, int size)
        {
            using var texture = new Texture2D(_graphics, size, size);
            texture.SetData(pixels);
            using var stream = new MemoryStream();
            texture.SaveAsPng(stream, size, size);
            return stream.ToArray();
        }

        private Color[] Render(int width, int height, Camera camera, ModelPreviewOptions options)
        {
            if (_target == null || _target.Width != width || _target.Height != height)
            {
                _target?.Dispose();
                _target = new RenderTarget2D(_graphics, width, height, false, SurfaceFormat.Color,
                    DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
            }
            _surface ??= new BasicEffect(_graphics);
            _lines ??= new BasicEffect(_graphics) { VertexColorEnabled = true };
            _wireframe ??= new RasterizerState { FillMode = FillMode.WireFrame, CullMode = CullMode.None, DepthBias = -0.00002f };

            RenderTargetBinding[] previousTargets = _graphics.GetRenderTargets();
            Viewport previousViewport = _graphics.Viewport;
            BlendState blend = _graphics.BlendState;
            DepthStencilState depth = _graphics.DepthStencilState;
            RasterizerState rasterizer = _graphics.RasterizerState;
            SamplerState sampler = _graphics.SamplerStates[0];

            _graphics.SetRenderTarget(_target);
            _graphics.Clear(new Color(48, 52, 62));
            _graphics.BlendState = BlendState.Opaque;
            _graphics.RasterizerState = RasterizerState.CullNone;
            DrawBackground();

            DrawReference(camera, options);

            _graphics.DepthStencilState = DepthStencilState.Default;
            _lines.World = Matrix.Identity;
            _lines.View = camera.View;
            _lines.Projection = camera.Projection;
            if (options.Grid) DrawLines(GridLines(), PrimitiveType.LineList);

            _graphics.RasterizerState = RasterizerState.CullCounterClockwise;
            _graphics.SamplerStates[0] = SamplerState.LinearWrap;
            if (_model == null) { }
            else if (ShowsWeights(options)) DrawWeights(camera, options);
            else DrawModel(camera, options, false);
            if (options.Wireframe && _model != null)
            {
                _graphics.RasterizerState = _wireframe;
                DrawModel(camera, options, true);
            }

            _graphics.RasterizerState = RasterizerState.CullNone;
            var overlay = new List<VertexPositionColor>();
            if (options.Normals && _build != null) AddNormals(overlay);
            if (options.Bounds) AddBox(overlay, _bounds, new Color(255, 214, 120));
            if (options.ScaleFigure) AddFigure(overlay, camera);
            if (overlay.Count > 0) DrawLines(overlay, PrimitiveType.LineList);
            if (options.Pivot)
            {
                // Drawn over the model: the pivot is usually inside it.
                _graphics.DepthStencilState = DepthStencilState.None;
                float length = Math.Max((_bounds.Max - _bounds.Min).Length() * 0.18f, 0.05f);
                var axes = new List<VertexPositionColor>
                {
                    new VertexPositionColor(Vector3.Zero, Color.Red), new VertexPositionColor(Vector3.UnitX * length, Color.Red),
                    new VertexPositionColor(Vector3.Zero, Color.LimeGreen), new VertexPositionColor(Vector3.UnitY * length, Color.LimeGreen),
                    new VertexPositionColor(Vector3.Zero, Color.DodgerBlue), new VertexPositionColor(Vector3.UnitZ * length, Color.DodgerBlue),
                };
                DrawLines(axes, PrimitiveType.LineList);
            }

            _graphics.SetRenderTargets(previousTargets);
            _graphics.Viewport = previousViewport;
            _graphics.BlendState = blend ?? BlendState.Opaque;
            _graphics.DepthStencilState = depth ?? DepthStencilState.Default;
            _graphics.RasterizerState = rasterizer ?? RasterizerState.CullCounterClockwise;
            _graphics.SamplerStates[0] = sampler ?? SamplerState.LinearWrap;

            var pixels = new Color[width * height];
            _target.GetData(pixels);
            return pixels;
        }

        private void DrawBackground()
        {
            Color top = new Color(92, 100, 118), bottom = new Color(34, 36, 44);
            var quad = new[]
            {
                new VertexPositionColor(new Vector3(-1, 1, 0), top), new VertexPositionColor(new Vector3(1, 1, 0), top),
                new VertexPositionColor(new Vector3(-1, -1, 0), bottom), new VertexPositionColor(new Vector3(1, -1, 0), bottom),
            };
            _graphics.DepthStencilState = DepthStencilState.None;
            _lines.World = _lines.View = _lines.Projection = Matrix.Identity;
            foreach (EffectPass pass in _lines.CurrentTechnique.Passes)
            {
                pass.Apply();
                _graphics.DrawUserPrimitives(PrimitiveType.TriangleStrip, quad, 0, 2);
            }
        }

        private void DrawModel(Camera camera, ModelPreviewOptions options, bool wireframe)
        {
            _surface.View = camera.View;
            _surface.Projection = camera.Projection;
            _surface.LightingEnabled = !wireframe;
            _surface.PreferPerPixelLighting = true;
            _surface.AmbientLightColor = new Vector3(0.28f);
            Light(_surface.DirectionalLight0, new Vector3(-0.5f, 0.6f, -0.65f), new Vector3(0.75f, 0.72f, 0.68f));
            Light(_surface.DirectionalLight1, new Vector3(0.8f, 0.25f, -0.3f), new Vector3(0.28f, 0.3f, 0.36f));
            Light(_surface.DirectionalLight2, new Vector3(-0.1f, -0.8f, 0.2f), new Vector3(0.3f, 0.3f, 0.3f));

            var transforms = new Matrix[_model.Model.Bones.Count];
            _model.Model.CopyAbsoluteBoneTransformsTo(transforms);
            foreach (ModelMesh mesh in _model.Model.Meshes)
            {
                _surface.World = mesh.ParentBone != null ? transforms[mesh.ParentBone.Index] : Matrix.Identity;
                bool dimmed = options.Highlight.Count > 0 && !options.Highlight.Contains(mesh.Name);
                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    var material = part.Effect as MaterialEffect;
                    Vector3 color = material?.DiffuseColor ?? (part.Effect as BasicEffect)?.DiffuseColor ?? new Vector3(0.6f);
                    float roughness = material?.Roughness ?? 0.6f;
                    float metallic = material?.Metallic ?? 0;
                    if (dimmed) color *= 0.25f;
                    color *= options.Brightness;
                    _surface.DiffuseColor = wireframe ? new Vector3(0.05f) : color * (1 - metallic * 0.35f);
                    _surface.SpecularColor = Vector3.Lerp(new Vector3(0.6f), color, metallic) * (1 - roughness) * (dimmed ? 0.2f : 1);
                    _surface.SpecularPower = 4 + (1 - roughness) * (1 - roughness) * 120;
                    Texture2D texture = wireframe ? null : material?.AlbedoMap;
                    _surface.TextureEnabled = texture != null;
                    _surface.Texture = texture;
                    // Painted textures do not tile, and pixel art stays sharp here.
                    bool painted = _build?.Paint != null && _build.Meshes.Any(m => m.Painted && m.Part == mesh.Name);
                    _graphics.SamplerStates[0] = !painted ? SamplerState.LinearWrap
                        : _build.Paint.Texture.Pixel ? SamplerState.PointClamp : SamplerState.LinearClamp;

                    _graphics.SetVertexBuffer(_poseSkin?.Resolve(part.VertexBuffer) ?? part.VertexBuffer);
                    _graphics.Indices = part.IndexBuffer;
                    foreach (EffectPass pass in _surface.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        _graphics.DrawIndexedPrimitives(PrimitiveType.TriangleList, part.VertexOffset, part.StartIndex, part.PrimitiveCount);
                    }
                }
            }
        }

        private static void Light(Microsoft.Xna.Framework.Graphics.DirectionalLight light, Vector3 direction, Vector3 color)
        {
            light.Enabled = true;
            light.Direction = Vector3.Normalize(direction);
            light.DiffuseColor = color;
            light.SpecularColor = color;
        }

        private void DrawLines(List<VertexPositionColor> lines, PrimitiveType type)
        {
            if (lines.Count < 2) return;
            VertexPositionColor[] vertices = lines.ToArray();
            foreach (EffectPass pass in _lines.CurrentTechnique.Passes)
            {
                pass.Apply();
                _graphics.DrawUserPrimitives(type, vertices, 0, vertices.Length / 2);
            }
        }

        private List<VertexPositionColor> GridLines()
        {
            // 1 m cells, or 10 cm ones for something small.
            Vector3 size = _bounds.Max - _bounds.Min;
            float reach = Math.Max(Math.Max(size.X, size.Y), size.Z);
            float cell = reach < 0.6f ? 0.1f : reach > 30 ? 10 : 1;
            int half = (int)Math.Clamp(MathF.Ceiling(reach / cell) + 1, 2, 20);
            var lines = new List<VertexPositionColor>();
            for (int i = -half; i <= half; i++)
            {
                Color color = i == 0 ? new Color(150, 156, 170) : new Color(86, 92, 106);
                lines.Add(new VertexPositionColor(new Vector3(i * cell, -half * cell, 0), color));
                lines.Add(new VertexPositionColor(new Vector3(i * cell, half * cell, 0), color));
                lines.Add(new VertexPositionColor(new Vector3(-half * cell, i * cell, 0), color));
                lines.Add(new VertexPositionColor(new Vector3(half * cell, i * cell, 0), color));
            }
            return lines;
        }

        private void AddNormals(List<VertexPositionColor> lines)
        {
            float length = (_bounds.Max - _bounds.Min).Length() * 0.025f;
            foreach (GenMesh mesh in _build.Meshes)
                for (int i = 0; i < mesh.Positions.Length && lines.Count < 60000; i++)
                {
                    lines.Add(new VertexPositionColor(mesh.Positions[i], Color.Cyan));
                    lines.Add(new VertexPositionColor(mesh.Positions[i] + mesh.Normals[i] * length, Color.Cyan));
                }
        }

        private static void AddBox(List<VertexPositionColor> lines, BoundingBox box, Color color)
        {
            Vector3[] c = box.GetCorners();
            int[] edges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
            foreach (int i in edges) lines.Add(new VertexPositionColor(c[i], color));
        }

        // A plain outline of a 1.75 m person, turned to the camera.
        private void AddFigure(List<VertexPositionColor> lines, Camera camera)
        {
            BoundingBox box = Figure(out float x);
            var origin = new Vector3(x, box.Min.Y, box.Min.Z);
            Vector3 right = camera.Right, up = Vector3.UnitZ;
            var color = new Color(190, 196, 210);
            void Line(float x0, float z0, float x1, float z1)
            {
                lines.Add(new VertexPositionColor(origin + right * x0 + up * z0, color));
                lines.Add(new VertexPositionColor(origin + right * x1 + up * z1, color));
            }
            for (int i = 0; i < 12; i++)
            {
                float a = MathHelper.TwoPi * i / 12, b = MathHelper.TwoPi * (i + 1) / 12;
                Line(0.11f * MathF.Cos(a), 1.64f + 0.11f * MathF.Sin(a), 0.11f * MathF.Cos(b), 1.64f + 0.11f * MathF.Sin(b));
            }
            Line(0, 1.53f, 0, 0.9f);
            Line(-0.22f, 1.45f, 0.22f, 1.45f);
            Line(-0.22f, 1.45f, -0.25f, 0.85f);
            Line(0.22f, 1.45f, 0.25f, 0.85f);
            Line(0, 0.9f, -0.14f, 0);
            Line(0, 0.9f, 0.14f, 0);
        }

        public void Dispose()
        {
            SetModel(null, null, false);
            ReleasePose();
            _target?.Dispose();
            _surface?.Dispose();
            _lines?.Dispose();
            _wireframe?.Dispose();
            DisposeReferences();
        }
    }
}
