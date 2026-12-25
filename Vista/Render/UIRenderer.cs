using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>The pixel shaders the host loaded for Vista ("UIBox", "UIBlur", "UITextGradient", "Aurora", ...).</summary>
    public class UIEffectRegistry
    {
        private readonly Dictionary<string, Effect> _effects = new Dictionary<string, Effect>(StringComparer.OrdinalIgnoreCase);

        public void Register(string name, Effect effect) => _effects[name] = effect;

        public Effect Get(string name) => name != null && _effects.TryGetValue(name, out Effect effect) ? effect : null;
    }

    /// <summary>
    /// Draws one UI layer with a SpriteBatch, restarting the batch only when the transform, shader, blend mode or
    /// clip rectangle change. Also renders what needs a texture first (blurred elements, the shared backdrop for
    /// glass), which must happen before the frame's back buffer is drawn to.
    /// </summary>
    public sealed class UIRenderer : IDisposable
    {
        private readonly GraphicsDevice _device;
        private readonly UIEffectRegistry _effects;
        public SpriteBatch Batch { get; }
        public Texture2D White { get; }

        private Matrix _canvas = Matrix.Identity, _world = Matrix.Identity;
        private Vector2 _canvasSize;
        private float _scale = 1;
        private bool _transformed;

        private bool _begun;
        private Matrix _matrix;
        private UIBlend _batchBlend;
        private Rectangle? _batchClip;

        public UIBlend Blend { get; set; }
        private readonly Stack<Rectangle?> _clips = new Stack<Rectangle?>();
        private Rectangle? _clip;

        private readonly Dictionary<string, Texture2D> _gradients = new Dictionary<string, Texture2D>();

        private static readonly BlendState Screen = new BlendState
        {
            ColorSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.InverseDestinationColor,
            ColorDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.One,
            AlphaSourceBlend = Microsoft.Xna.Framework.Graphics.Blend.One,
            AlphaDestinationBlend = Microsoft.Xna.Framework.Graphics.Blend.InverseSourceAlpha,
        };
        private static readonly RasterizerState Plain = new RasterizerState { CullMode = CullMode.None };
        private static readonly RasterizerState Scissor = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };

        public UIRenderer(GraphicsDevice device, UIEffectRegistry effects)
        {
            _device = device;
            _effects = effects ?? new UIEffectRegistry();
            Batch = new SpriteBatch(device);
            White = new Texture2D(device, 1, 1);
            White.SetData(new[] { Color.White });
        }

        /// <summary>Viewport pixels per UI unit.</summary>
        public float Scale => _scale;
        public Vector2 CanvasSize => _canvasSize;

        public void Begin(float scale, Vector2 canvasSize)
        {
            _scale = scale;
            _canvas = Matrix.CreateScale(scale, scale, 1);
            _canvasSize = canvasSize;
            _world = Matrix.Identity;
            _transformed = false;
            Blend = UIBlend.Normal;
            _clip = null;
            _clips.Clear();
        }

        public void End() => Flush();

        private void Flush()
        {
            if (!_begun) return;
            Batch.End();
            _begun = false;
        }

        public void SetWorld(UIElement element)
        {
            _world = element.World;
            _transformed = element.IsTransformed;
        }

        public bool Intersects(float x, float y, float w, float h) =>
            x < _canvasSize.X && y < _canvasSize.Y && x + w > 0 && y + h > 0;

        private Matrix Matrix_ => _world * _canvas;

        private void BeginBatch(Effect effect)
        {
            if (_clip is Rectangle clip) _device.ScissorRectangle = clip;
            BlendState blend = Blend == UIBlend.Add ? BlendState.Additive : Blend == UIBlend.Screen ? Screen : BlendState.AlphaBlend;
            _matrix = Matrix_;
            _batchBlend = Blend;
            _batchClip = _clip;
            Batch.Begin(SpriteSortMode.Deferred, blend, SamplerState.LinearClamp, DepthStencilState.None,
                        _clip == null ? Plain : Scissor, effect, _matrix);
            _begun = true;
        }

        /// <summary>The batch for plain quads and text under the current transform, blend mode and clip.</summary>
        public SpriteBatch TextBatch()
        {
            if (_begun && (_matrix != Matrix_ || _batchBlend != Blend || _batchClip != _clip)) Flush();
            if (!_begun) BeginBatch(null);
            return Batch;
        }

        /// <summary>One quad through a shader. Parameters apply when a batch ends, so it gets its own.</summary>
        public void ShaderQuad(Effect effect, Vector4 rect, Color color, Texture2D texture = null, Rectangle? source = null)
        {
            Flush();
            BeginBatch(effect);
            Texture2D used = texture ?? White;
            var size = source is Rectangle s ? new Vector2(s.Width, s.Height) : new Vector2(used.Width, used.Height);
            Batch.Draw(used, new Vector2(rect.X, rect.Y), source, color, 0, Vector2.Zero,
                       new Vector2(rect.Z / size.X, rect.W / size.Y), SpriteEffects.None, 0);
            Flush();
        }

        public Effect Effect(string name) => _effects.Get(name);

        private readonly Dictionary<string, Texture2D> _images = new();

        /// <summary>An image file, loaded once; null when it cannot be read.</summary>
        public Texture2D Image(string path)
        {
            if (_images.TryGetValue(path, out Texture2D texture)) return texture;
            try
            {
                using var stream = System.IO.File.OpenRead(path);
                texture = Texture2D.FromStream(_device, stream);
            }
            catch (Exception e) { UIManager.Log?.Invoke($"Vista: no image '{path}': {e.Message}"); }
            return _images[path] = texture;
        }

        /// <summary>A texture with hard pixel edges (pixel art).</summary>
        public void PixelQuad(Texture2D texture, Vector4 rect, Color color)
        {
            Flush();
            if (_clip is Rectangle clip) _device.ScissorRectangle = clip;
            Batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.PointClamp, DepthStencilState.None,
                        _clip == null ? Plain : Scissor, null, Matrix_);
            Batch.Draw(texture, new Vector2(rect.X, rect.Y), null, color, 0, Vector2.Zero,
                       new Vector2(rect.Z / texture.Width, rect.W / texture.Height), SpriteEffects.None, 0);
            Batch.End();
        }

        /// <summary>A part of a texture, smoothly filtered (pictures).</summary>
        public void SmoothQuad(Texture2D texture, Rectangle source, Vector4 rect, Color color)
        {
            Flush();
            if (_clip is Rectangle clip) _device.ScissorRectangle = clip;
            Batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None,
                        _clip == null ? Plain : Scissor, null, Matrix_);
            Batch.Draw(texture, new Vector2(rect.X, rect.Y), source, color, 0, Vector2.Zero,
                       new Vector2(rect.Z / source.Width, rect.W / source.Height), SpriteEffects.None, 0);
            Batch.End();
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  SHAPES
        ////////////////////////////////////////////////////////////////////////////////

        public void Rect(float x, float y, float w, float h, Vector4 color, float alpha)
        {
            if (w <= 0 || h <= 0 || color.W <= 0) return;
            TextBatch().Draw(White, new Vector2(x, y), null, UIStyles.Premultiply(color, alpha), 0f, Vector2.Zero,
                             new Vector2(w, h), SpriteEffects.None, 0f);
        }

        /// <summary>A rounded rectangle (UI units) in one colour.</summary>
        public void Fill(Vector4 rect, Vector4 radii, Vector4 color, float alpha)
        {
            if (color.W <= 0) return;
            if (radii == Vector4.Zero && !_transformed) Rect(rect.X, rect.Y, rect.Z, rect.W, color, alpha);
            else Box(rect, radii, 0, 0, 0, 0, UIStyles.Premultiply(color, alpha), White, null);
        }

        public void Gradient(Vector4 rect, Vector4 radii, CssGradient gradient, string key, float alpha)
        {
            Texture2D texture = GradientTexture(gradient, key, new Vector2(rect.Z, rect.W));
            if (texture == null || rect.Z <= 0 || rect.W <= 0) return;
            if (radii == Vector4.Zero && !_transformed)
                TextBatch().Draw(texture, new Vector2(rect.X, rect.Y), null, Color.White * alpha, 0f, Vector2.Zero,
                                 new Vector2(rect.Z / texture.Width, rect.W / texture.Height), SpriteEffects.None, 0f);
            else Box(rect, radii, 0, 0, 0, 0, Color.White * alpha, texture, null);
        }

        public void Border(Vector4 rect, Vector4 radii, float width, Vector4 color, float alpha)
        {
            if (color.W <= 0 || width <= 0) return;
            if (!Box(rect, radii, 1, width, 0, 0, UIStyles.Premultiply(color, alpha), White, null))
            {
                Rect(rect.X, rect.Y, rect.Z, width, color, alpha);
                Rect(rect.X, rect.Y + rect.W - width, rect.Z, width, color, alpha);
                Rect(rect.X, rect.Y, width, rect.W, color, alpha);
                Rect(rect.X + rect.Z - width, rect.Y, width, rect.W, color, alpha);
            }
        }

        public void Shadow(Vector4 rect, Vector4 radii, BoxShadow shadow, float alpha)
        {
            Color color = UIStyles.Premultiply(shadow.Color, alpha);
            if (shadow.Inset) Box(rect, radii, 3, 0, shadow.Blur, shadow.Spread, color, White, shadow.Offset);
            else Box(rect, radii, 2, 0, shadow.Blur, shadow.Spread, color, White, shadow.Offset);
        }

        /// <summary>The signed distance box shader. Mode: 0 fill, 1 border, 2 outer shadow, 3 inset shadow.</summary>
        private bool Box(Vector4 rect, Vector4 radii, int mode, float border, float blur, float spread, Color color,
                         Texture2D texture, Vector2? offset, Rectangle? source = null)
        {
            Effect effect = _effects.Get("UIBox");
            if (effect == null) return false;
            Vector2 shift = offset ?? Vector2.Zero;
            float pad = mode == 2 ? blur + Math.Max(0, spread) + Math.Max(Math.Abs(shift.X), Math.Abs(shift.Y)) + 2 : 1;
            var quad = new Vector4(rect.X - pad, rect.Y - pad, rect.Z + pad * 2, rect.W + pad * 2);

            // The texture coordinates of the quad, so the shader can work back to UI units.
            var textureSize = new Vector2(texture.Width, texture.Height);
            Vector2 uvMin = Vector2.Zero, uvSize = Vector2.One;
            if (source is Rectangle s)
            {
                uvMin = new Vector2(s.X, s.Y) / textureSize;
                uvSize = new Vector2(s.Width, s.Height) / textureSize;
            }
            effect.Parameters["UVMin"]?.SetValue(uvMin);
            effect.Parameters["UVSize"]?.SetValue(uvSize);
            effect.Parameters["QuadSize"]?.SetValue(new Vector2(quad.Z, quad.W));
            effect.Parameters["BoxSize"]?.SetValue(new Vector2(rect.Z, rect.W));
            effect.Parameters["Pad"]?.SetValue(pad);
            effect.Parameters["Radii"]?.SetValue(radii);
            effect.Parameters["Mode"]?.SetValue((float)mode);
            effect.Parameters["BorderWidth"]?.SetValue(border);
            effect.Parameters["Blur"]?.SetValue(blur);
            effect.Parameters["Spread"]?.SetValue(spread);
            effect.Parameters["Offset"]?.SetValue(shift);
            // A gradient is stretched over the box, not over the quad with its padding.
            ShaderQuad(effect, quad, color, texture, source);
            return true;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  GRADIENTS AND GRADIENT TEXT
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Bakes a gradient into a small texture that is stretched over the element.</summary>
        private Texture2D GradientTexture(CssGradient gradient, string key, Vector2 size)
        {
            bool angled = gradient.Kind == GradientKind.Linear && gradient.Angle % 90 != 0;
            // An angled gradient line depends on the box's shape.
            if (angled) key += "@" + Math.Round(size.X / Math.Max(1, size.Y), 1);
            if (_gradients.TryGetValue(key, out Texture2D cached)) return cached;

            Texture2D texture;
            if (gradient.Kind == GradientKind.Radial || angled)
            {
                const int n = 128;
                var data = new Color[n * n];
                float radians = MathHelper.ToRadians(gradient.Angle);
                var direction = new Vector2(MathF.Sin(radians), -MathF.Cos(radians));
                float length = MathF.Abs(size.X * direction.X) + MathF.Abs(size.Y * direction.Y);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n - 0.5f;
                        // Radial: an ellipse reaching the corners (CSS's default farthest-corner).
                        float t = gradient.Kind == GradientKind.Radial
                            ? MathF.Sqrt(u * u + v * v) * 2f / MathF.Sqrt(2f)
                            : (u * size.X * direction.X + v * size.Y * direction.Y) / Math.Max(1, length) + 0.5f;
                        data[y * n + x] = UIStyles.Premultiply(gradient.Sample(t), 1f);
                    }
                texture = new Texture2D(_device, n, n);
                texture.SetData(data);
            }
            else
            {
                const int steps = 256;
                bool vertical = gradient.Angle == 0 || gradient.Angle == 180;
                bool reverse = gradient.Angle == 0 || gradient.Angle == 270;
                var data = new Color[steps];
                for (int i = 0; i < steps; i++)
                {
                    float t = (i + 0.5f) / steps;
                    data[i] = UIStyles.Premultiply(gradient.Sample(reverse ? 1f - t : t), 1f);
                }
                texture = vertical ? new Texture2D(_device, 1, steps) : new Texture2D(_device, steps, 1);
                texture.SetData(data);
            }
            _gradients[key] = texture;
            return texture;
        }

        /// <summary>The element's box in viewport pixels, transforms included.</summary>
        public Vector4 ViewportBounds(UIElement element)
        {
            Matrix m = element.World * _canvas;
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector2 corner = element.Position + element.Size * new Vector2(i & 1, i >> 1);
                Vector4 p = Vector4.Transform(new Vector4(corner, 0, 1), m);
                var screen = new Vector2(p.X, p.Y) / (p.W == 0 ? 1 : p.W);
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            return new Vector4(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }

        private readonly Vector4[] _stops = new Vector4[6];
        private readonly float[] _positions = new float[6];

        /// <summary>
        /// Until <see cref="EndTextGradient"/>, what is drawn (white glyphs) takes the gradient's colour by its place
        /// over the element. <paramref name="offset"/> slides the colours; <paramref name="shine"/> (position 0..1,
        /// width, strength) adds a band of light.
        /// </summary>
        public bool BeginTextGradient(UIElement element, CssGradient gradient, float offset, Vector3 shine = default)
        {
            Effect effect = _effects.Get("UITextGradient");
            if (effect == null) return false;
            float radians = MathHelper.ToRadians(gradient.Angle);

            Flush();
            // Unused slots repeat the last stop.
            int count = gradient.Stops.Count;
            for (int i = 0; i < 6; i++)
            {
                _stops[i] = gradient.Stops[Math.Min(i, count - 1)];
                _positions[i] = i < count ? gradient.Positions[i] : 1;
            }
            effect.Parameters["Stops"]?.SetValue(_stops);
            effect.Parameters["Positions"]?.SetValue(_positions);
            effect.Parameters["Area"]?.SetValue(ViewportBounds(element));
            effect.Parameters["Direction"]?.SetValue(new Vector2(MathF.Sin(radians), -MathF.Cos(radians)));
            effect.Parameters["Offset"]?.SetValue(offset);
            effect.Parameters["Shine"]?.SetValue(shine);
            BeginBatch(effect);
            return true;
        }

        public void EndTextGradient() => Flush();

        ////////////////////////////////////////////////////////////////////////////////
        //  CLIPPING
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Clips to the element's box. A rotated box clips to its bounding box; corners stay square.</summary>
        public void PushClip(UIElement element)
        {
            Flush();
            Vector4 b = ViewportBounds(element);
            var area = new Rectangle((int)b.X, (int)b.Y, (int)MathF.Ceiling(b.Z), (int)MathF.Ceiling(b.W));
            Rectangle limit = _clip ?? new Rectangle(0, 0, _device.Viewport.Width, _device.Viewport.Height);
            _clips.Push(_clip);
            _clip = Rectangle.Intersect(area, limit);
        }

        public void PopClip()
        {
            Flush();
            _clip = _clips.Pop();
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  LAYERS (need a texture first)
        ////////////////////////////////////////////////////////////////////////////////

        private struct Layer
        {
            public RenderTarget2D Texture;
            /// <summary>Where it goes, in UI units.</summary>
            public Vector4 Rect;
            public Rectangle Used;
        }

        private readonly Dictionary<UIElement, Layer> _layers = new Dictionary<UIElement, Layer>();
        private readonly List<RenderTarget2D> _pool = new List<RenderTarget2D>();
        private readonly List<RenderTarget2D> _taken = new List<RenderTarget2D>();
        private Layer? _backdrop;
        private UIElement _rendering;

        private RenderTarget2D Take(int width, int height)
        {
            width = (Math.Max(1, width) + 63) / 64 * 64;
            height = (Math.Max(1, height) + 63) / 64 * 64;
            foreach (RenderTarget2D free in _pool)
                if (free.Width == width && free.Height == height)
                {
                    _pool.Remove(free);
                    _taken.Add(free);
                    return free;
                }
            var target = new RenderTarget2D(_device, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0,
                                            RenderTargetUsage.DiscardContents);
            _taken.Add(target);
            return target;
        }

        /// <summary>Drops the last frame's layers; their textures can be used again.</summary>
        public void ReleaseLayers()
        {
            _layers.Clear();
            _backdrop = null;
            // Textures nothing asked for last frame are freed.
            foreach (RenderTarget2D unused in _pool) unused.Dispose();
            _pool.Clear();
            _pool.AddRange(_taken);
            _taken.Clear();
        }

        /// <summary>Renders an element's subtree, blurred, into a texture drawn later in place of it.</summary>
        public void PrepareBlur(UIElement element, float scale, Vector2 canvasSize)
        {
            _canvasSize = canvasSize;
            _scale = scale;
            _canvas = Matrix.CreateScale(scale, scale, 1);
            float blur = element.EffectiveBlur, pad = blur * 2 + 24;
            Vector4 bounds = ViewportBounds(element);
            var rect = new Vector4(bounds.X / scale - pad, bounds.Y / scale - pad, bounds.Z / scale + pad * 2, bounds.W / scale + pad * 2);
            _layers[element] = Render(element, rect, scale * 0.5f, blur * scale * 0.5f, canvasSize);
        }

        /// <summary>Renders the element the glass panels blur, at quarter size.</summary>
        public void PrepareBackdrop(UIElement element, float blur, float scale, Vector2 canvasSize)
        {
            _backdrop = Render(element, new Vector4(0, 0, canvasSize.X, canvasSize.Y), scale * 0.25f, blur * scale * 0.25f, canvasSize);
        }

        private Layer Render(UIElement element, Vector4 rect, float scale, float blurPixels, Vector2 canvasSize)
        {
            int width = (int)MathF.Ceiling(rect.Z * scale), height = (int)MathF.Ceiling(rect.W * scale);
            RenderTarget2D first = Take(width, height);
            _device.SetRenderTarget(first);
            _device.Clear(Color.Transparent);

            _canvas = Matrix.CreateTranslation(-rect.X, -rect.Y, 0) * Matrix.CreateScale(scale, scale, 1);
            _canvasSize = canvasSize;
            _scale = scale;
            Blend = UIBlend.Normal;
            _clip = null;
            _clips.Clear();
            _rendering = element;
            element.DrawContents(this);
            Flush();
            _rendering = null;

            var used = new Rectangle(0, 0, width, height);
            if (blurPixels > 0.25f && _effects.Get("UIBlur") is Effect effect)
            {
                RenderTarget2D second = Take(width, height);
                BlurPass(effect, first, second, used, new Vector2(blurPixels / first.Width, 0));
                BlurPass(effect, second, first, used, new Vector2(0, blurPixels / first.Height));
            }
            return new Layer { Texture = first, Rect = rect, Used = used };
        }

        private void BlurPass(Effect effect, Texture2D source, RenderTarget2D target, Rectangle used, Vector2 step)
        {
            _device.SetRenderTarget(target);
            _device.Clear(Color.Transparent);
            effect.Parameters["Step"]?.SetValue(step);
            Batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, Plain, effect);
            Batch.Draw(source, used, used, Color.White);
            Batch.End();
        }

        /// <summary>Draws the element's prepared blurred picture instead of the element, when there is one.</summary>
        internal bool DrawBlurred(UIElement element)
        {
            if (element == _rendering || !_layers.TryGetValue(element, out Layer layer)) return false;
            Flush();
            Matrix world = _world;
            _world = Matrix.Identity;
            SpriteBatch batch = TextBatch();
            batch.Draw(layer.Texture, new Vector2(layer.Rect.X, layer.Rect.Y), layer.Used, Color.White, 0, Vector2.Zero,
                       new Vector2(layer.Rect.Z / layer.Used.Width, layer.Rect.W / layer.Used.Height), SpriteEffects.None, 0);
            Flush();
            _world = world;
            return true;
        }

        /// <summary>The blurred backdrop behind a glass panel.</summary>
        internal void Backdrop(UIElement element, Vector4 rect, Vector4 radii, float alpha)
        {
            if (_backdrop is not Layer layer || element == _rendering) return;
            Vector4 bounds = ViewportBounds(element);
            float toTexture = layer.Used.Width / layer.Rect.Z / _scale;
            var source = new Rectangle((int)(bounds.X * toTexture), (int)(bounds.Y * toTexture),
                                       Math.Max(1, (int)(bounds.Z * toTexture)), Math.Max(1, (int)(bounds.W * toTexture)));
            Box(rect, radii, 0, 0, 0, 0, Color.White * alpha, layer.Texture, null, source);
        }

        public void Dispose()
        {
            foreach (Texture2D texture in _gradients.Values) texture.Dispose();
            foreach (Texture2D texture in _images.Values) texture?.Dispose();
            _images.Clear();
            foreach (RenderTarget2D target in _pool) target.Dispose();
            foreach (RenderTarget2D target in _taken) target.Dispose();
            _gradients.Clear();
            _pool.Clear();
            _taken.Clear();
            White.Dispose();
            Batch.Dispose();
        }
    }
}
