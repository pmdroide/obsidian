using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Engine.Editor;
using Engine.Logic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Vista;
using Vista.Editing;

namespace Engine.Renderer.Helper
{
    /// <summary>
    /// Draws a Vista document for Anvil's UI Editor with its own manager and renderer, so it looks as it does in the
    /// game without opening it there. Game thread only, except <see cref="TryGetFrame"/> and <see cref="Layout"/>.
    /// </summary>
    public sealed class UiPreviewRenderer : IDisposable
    {
        private const int MaxWidth = 3840, MaxHeight = 2160;

        private readonly GraphicsDevice _graphics;
        private readonly object _sync = new object();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private UIManager _ui;
        private UIRenderer _renderer;
        private SpriteBatch _batch;
        private Texture2D _white, _checker, _still;
        private RenderTarget2D _target;
        private string _xml, _css, _folder;
        private int _revision;
        private UiPreviewOptions _options = new UiPreviewOptions();
        private IReadOnlyList<UiPreviewDrag> _drags = Array.Empty<UiPreviewDrag>();
        private readonly List<(int Element, Point At, float Wheel)> _scrolls = new List<(int, Point, float)>();
        private bool _dirty, _reload;
        private double _lastDraw;
        private string _error;

        private byte[] _frame = Array.Empty<byte>();
        private int _frameWidth, _frameHeight, _frameId;
        private UiPreviewLayout _layout = UiPreviewLayout.Empty;

        public UiPreviewRenderer(GraphicsDevice graphics) => _graphics = graphics;

        /// <summary>Set while the editor shows the preview; hidden it only draws for captures.</summary>
        public bool Visible;

        public UiPreviewLayout Layout { get { lock (_sync) return _layout; } }

        public void SetDocument(string xml, string css, string folder, int revision)
        {
            _xml = xml;
            _css = css;
            _folder = folder;
            _revision = revision;
            _drags = Array.Empty<UiPreviewDrag>();
            _reload = _dirty = true;
        }

        public void SetOptions(UiPreviewOptions options)
        {
            options ??= new UiPreviewOptions();
            // States and hidden elements are put on the loaded tree, so taking one away means loading again.
            if (!options.States.SequenceEqual(_options.States) || !options.Hidden.SequenceEqual(_options.Hidden) ||
                options.Motion != _options.Motion) _reload = true;
            _options = options;
            _dirty = true;
        }

        /// <summary>Starts the document's entrances again.</summary>
        public void Restart()
        {
            _ui?.Dispose();
            _ui = null;
            _reload = _dirty = true;
        }

        public void SetDrags(IReadOnlyList<UiPreviewDrag> drags)
        {
            _drags = drags ?? Array.Empty<UiPreviewDrag>();
            _dirty = true;
        }

        /// <summary>Turns the wheel over a pixel (negative scrolls down).</summary>
        public void Scroll(Point pixel, float wheel)
        {
            _scrolls.Add((-1, pixel, wheel));
            _dirty = true;
        }

        /// <summary>Scrolls the page so an element shows.</summary>
        public void ScrollTo(int element)
        {
            _scrolls.Add((element, default, 0));
            _dirty = true;
        }

        public bool SetSceneStill(Texture2D still)
        {
            _still?.Dispose();
            _still = still;
            _dirty = true;
            return true;
        }

        public bool WantsSceneStill => Visible && _still == null && _options.Backdrop == UiPreviewBackdrop.Scene;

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

        /// <summary>Once a frame: draws when something changed, or thirty times a second while playing.</summary>
        public void Render()
        {
            bool playing = _options.Motion == UiPreviewMotion.Playing;
            if (!Visible || _xml == null || GameUI.Fonts == null) return;
            double now = _clock.Elapsed.TotalSeconds;
            if (!_dirty && !(playing && now - _lastDraw >= 1 / 30.0)) return;
            Draw((float)Math.Min(now - _lastDraw, 0.1));
            _lastDraw = now;
        }

        /// <summary>Draws now, shown or not, and returns a PNG.</summary>
        public byte[] CapturePng()
        {
            if (_xml == null || GameUI.Fonts == null) return null;
            Draw(0);
            using var stream = new MemoryStream();
            _target.SaveAsPng(stream, _target.Width, _target.Height);
            return stream.ToArray();
        }

        private void Draw(float dt)
        {
            int width = Math.Clamp(_options.Width, 16, MaxWidth), height = Math.Clamp(_options.Height, 16, MaxHeight);
            bool settled = _options.Motion == UiPreviewMotion.Settled;
            bool reduced = UIMotion.Reduced;
            RenderTargetBinding[] targets = _graphics.GetRenderTargets();
            Rectangle scissor = _graphics.ScissorRectangle;
            try
            {
                UIMotion.Reduced = settled;
                bool loaded = _reload && Load(width, height);
                if (_target == null || _target.Width != width || _target.Height != height)
                {
                    _target?.Dispose();
                    _target = new RenderTarget2D(_graphics, width, height, false, SurfaceFormat.Color, DepthFormat.None);
                }
                if (_ui != null)
                {
                    _ui.ViewSize = new Point(width, height);
                    _ui.PreviewTime = settled ? _options.Time : null;
                    // A new tree: an edit while playing shouldn't replay the entrances.
                    Step(loaded && !settled && _played ? 10f : dt);
                    foreach (var (element, at, wheel) in _scrolls) Scroll(element, at, wheel);
                    _scrolls.Clear();
                    Apply();
                    Step(0);
                    // Components react to where they were laid out (a reveal once it is on screen): one pass later.
                    if (settled) Step(0);
                    _played |= !settled;
                }

                _renderer ??= new UIRenderer(_graphics, GameUI.Effects);
                _renderer.ReleaseLayers();
                _ui?.Prepare(_renderer);
                _graphics.SetRenderTarget(_target);
                DrawBackdrop(width, height);
                _ui?.Draw(_renderer);
                ReadBack(width, height);
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                EditorBridge.Log("UI preview: " + ex);
            }
            finally
            {
                UIMotion.Reduced = reduced;
                _graphics.SetRenderTargets(targets);
                _graphics.ScissorRectangle = scissor;
                _dirty = false;
            }
        }

        private bool _played;

        private void Step(float dt)
        {
            _ui.SetPointer(new Vector2(-10000, -10000), false, 0, false);
            _ui.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(dt)));
        }

        // A failed load keeps the last picture and reports why.
        private bool Load(int width, int height)
        {
            _reload = false;
            var scrolls = Elements().Select(e => (Id: Source(e), Offset: e.Component<ScrollView>()?.Offset ?? 0))
                .Where(s => s.Offset > 0).ToList();
            var ui = new UIManager(_graphics, GameUI.Fonts) { ReferenceHeight = 1080, ViewSize = new Point(width, height) };
            try
            {
                ui.LoadText(UISource.Preview(_xml), _css, _folder);
                if (ui.RootView == null) throw new InvalidDataException("the document has no body");
            }
            catch (Exception ex)
            {
                ui.Dispose();
                _error = ex.Message;
                return false;
            }
            _error = null;
            _ui?.Dispose();
            _ui = ui;

            var elements = Elements().ToDictionary(e => e, Source);
            foreach (UiPreviewState state in _options.States)
                foreach (var pair in elements)
                    if (pair.Value == state.Element) _ui.SetClass(pair.Key.DomNode, state.Class, state.On);
            foreach (var pair in elements)
                if (_options.Hidden.Contains(pair.Value)) pair.Key.RuntimeOpacity = 0;

            if (scrolls.Count > 0)
            {
                // A scroll view knows how far it can go once it has been laid out.
                Step(0);
                foreach (var (id, offset) in scrolls)
                    elements.FirstOrDefault(p => p.Value == id).Key?.Component<ScrollView>()?.ScrollTo(offset, true);
            }
            return true;
        }

        private void Scroll(int element, Point at, float wheel)
        {
            if (element >= 0)
            {
                UIElement target = Elements().FirstOrDefault(e => Source(e) == element);
                for (UIElement p = target?.Parent; p != null; p = p.Parent)
                    if (p.Component<ScrollView>() is { } view)
                    {
                        view.ScrollIntoView(target);
                        break;
                    }
                return;
            }
            var point = new Vector2(at.X, at.Y) / _ui.Scale;
            ScrollView under = _ui.Pick(point).Select(e => e.Component<ScrollView>()).FirstOrDefault(v => v != null);
            under?.ScrollTo(under.Offset - wheel * 180, true);
        }

        private void Apply()
        {
            foreach (UIElement element in Elements())
            {
                int id = Source(element);
                UiPreviewDrag drag = _drags.FirstOrDefault(d => d.Element == id);
                bool dragged = id >= 0 && _drags.Count > 0 && drag.Element == id;
                element.RuntimeOffset = dragged ? drag.Offset / _ui.Scale : Vector2.Zero;
                element.RuntimeSize = dragged && drag.Size is Vector2 size ? size / _ui.Scale : null;
            }
        }

        private IEnumerable<UIElement> Elements() => _ui?.RootView == null ? Enumerable.Empty<UIElement>() : Walk(_ui.RootView);

        private static IEnumerable<UIElement> Walk(UIElement element)
        {
            yield return element;
            foreach (UIElement child in element.PaintOrder)
                foreach (UIElement below in Walk(child))
                    yield return below;
        }

        private static int Source(UIElement element) =>
            int.TryParse(element.DomNode?.GetAttribute(UISource.SourceAttribute), out int id) ? id : -1;

        private void DrawBackdrop(int width, int height)
        {
            _batch ??= new SpriteBatch(_graphics);
            if (_white == null)
            {
                _white = new Texture2D(_graphics, 1, 1);
                _white.SetData(new[] { Color.White });
                const int cell = 16;
                _checker = new Texture2D(_graphics, cell * 2, cell * 2);
                _checker.SetData(Enumerable.Range(0, cell * cell * 4)
                    .Select(i => (i % (cell * 2) < cell) == (i / (cell * 2) < cell) ? new Color(58, 60, 66) : new Color(44, 46, 51))
                    .ToArray());
            }
            Color clear = _options.Backdrop == UiPreviewBackdrop.Light ? new Color(226, 228, 232) : new Color(20, 22, 27);
            _graphics.Clear(clear);
            var all = new Rectangle(0, 0, width, height);
            if (_options.Backdrop == UiPreviewBackdrop.Checker)
            {
                _batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointWrap);
                _batch.Draw(_checker, all, all, Color.White);
                _batch.End();
            }
            else if (_options.Backdrop == UiPreviewBackdrop.Scene && _still != null)
            {
                _batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp);
                _batch.Draw(_still, all, Color.White);
                _batch.End();
            }
        }

        private void ReadBack(int width, int height)
        {
            var pixels = new byte[width * height * 4];
            _graphics.SetRenderTarget(null);
            _target.GetData(pixels);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                pixels[i + 3] = 255;
            }
            UiPreviewLayout layout = Snapshot(width, height);
            lock (_sync)
            {
                _frame = pixels;
                _frameWidth = width;
                _frameHeight = height;
                _frameId++;
                _layout = layout;
            }
        }

        private UiPreviewLayout Snapshot(int width, int height)
        {
            var elements = new List<UiPreviewElement>();
            float scale = _ui?.Scale ?? 1;
            void Add(UIElement e, Rectangle? clip, bool shown)
            {
                UIComputedStyle style = e.Style;
                if (style == null || style.DisplayNone) return;
                Vector2[] corners = e.Corners();
                for (int i = 0; i < corners.Length; i++) corners[i] *= scale;
                int id = Source(e);
                bool visible = shown && !style.Hidden && e.EffectiveOpacity >= 0.05f;
                if (id >= 0)
                    elements.Add(new UiPreviewElement(id, e.Position, e.Size, corners, clip, visible, style.PointerEvents,
                        e.IsTransformed, e.Component<ScrollView>() != null));
                if (style.ClipChildren)
                {
                    int left = (int)corners.Min(c => c.X), top = (int)corners.Min(c => c.Y);
                    var own = new Rectangle(left, top, (int)corners.Max(c => c.X) - left, (int)corners.Max(c => c.Y) - top);
                    clip = clip is Rectangle outer ? Rectangle.Intersect(outer, own) : own;
                }
                foreach (UIElement child in e.PaintOrder) Add(child, clip, shown);
            }
            if (_ui?.RootView != null) Add(_ui.RootView, null, true);
            return new UiPreviewLayout(_revision, width, height, scale, elements, _error);
        }

        public void Dispose()
        {
            _ui?.Dispose();
            _renderer?.Dispose();
            _batch?.Dispose();
            _white?.Dispose();
            _checker?.Dispose();
            _still?.Dispose();
            _target?.Dispose();
        }
    }
}
