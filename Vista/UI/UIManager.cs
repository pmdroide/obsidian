using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>
    /// One XML/CSS document: parses it with AngleSharp, mirrors it as a <see cref="UIElement"/> tree,
    /// lays it out and draws it with a SpriteBatch.
    ///
    /// Styles are cached. Changes made through this class (<see cref="SetClass"/>,
    /// <see cref="SetVariable"/>) restyle the affected subtree automatically; after editing the DOM
    /// directly, call <see cref="Invalidate"/> (attributes/classes) or <see cref="Refresh"/> (added or
    /// removed elements).
    /// </summary>
    public class UIManager : IDisposable
    {
        // Browsers give <body> an 8px margin; Vista lays out from the window edge.
        private const string BaseCss = "html, body { margin: 0; padding: 0; }";

        private IBrowsingContext _context;
        public IDocument Document { get; private set; }
        /// <summary>The folder of the loaded document; image paths are relative to it.</summary>
        public string DocumentFolder { get; private set; }
        public UIElement RootView { get; private set; }
        public UIFontRegistry Fonts { get; }

        /// <summary>
        /// Design height in UI units. When set (e.g. 1080), layout happens in a virtual canvas of that
        /// height and everything is scaled to the real viewport, so the UI looks the same at any
        /// resolution. 0 = one UI unit per pixel.
        /// </summary>
        public float ReferenceHeight { get; set; }
        /// <summary>Viewport pixels per UI unit (1 unless <see cref="ReferenceHeight"/> is set).</summary>
        public float Scale { get; private set; } = 1f;
        /// <summary>Pass to <c>SpriteBatch.Begin(transformMatrix: ...)</c> before <see cref="Draw"/>.</summary>
        public Matrix Transform => Matrix.CreateScale(Scale, Scale, 1f);

        /// <summary>Raised on the calling thread after <see cref="Load"/> replaces the document.</summary>
        public event Action Loaded;

        private GraphicsDevice _graphicsDevice;
        private readonly Dictionary<IElement, UIElement> _views = new Dictionary<IElement, UIElement>();
        private Dictionary<string, Keyframes> _keyframes = new Dictionary<string, Keyframes>();
        private Dictionary<string, string> _rootVariables = new Dictionary<string, string>();
        private readonly List<UIElement> _mounted = new List<UIElement>();
        private bool _needsMount;
        internal bool TreeChanged;

        /// <summary>Where Vista reports component errors.</summary>
        public static Action<string> Log = message => System.Diagnostics.Debug.WriteLine(message);
        public UIPointer Pointer { get; } = new UIPointer();
        /// <summary>The element with keyboard or gamepad focus (<c>[data-focus]</c>).</summary>
        public UIElement Focused { get; private set; }
        /// <summary>Raised with the element that was clicked (or activated while focused).</summary>
        public event Action<IElement> Clicked;

        private Vector2 _pointerViewport;
        private bool _pointerDown, _pointerActive;
        private int _wheel;
        private UIElement _pressed;

        public UIManager(GraphicsDevice device, UIFontRegistry fonts = null)
        {
            _graphicsDevice = device;
            Fonts = fonts ?? new UIFontRegistry();

            var renderDevice = new VistaRenderDevice
            {
                ViewPortWidth = device.Viewport.Width,
                ViewPortHeight = device.Viewport.Height,
                DeviceWidth = device.Viewport.Width,
                DeviceHeight = device.Viewport.Height,
                RenderWidth = (double)device.Viewport.Width,  // Safely cast to double
                RenderHeight = (double)device.Viewport.Height, // Safely cast to double
                FontSize = 16.0
            };

            // Inject your customized render layout properties into the runtime configuration
            var config = Configuration.Default
                .WithCss()
                .WithRenderDevice(renderDevice);

            _context = BrowsingContext.New(config);
        }

        /// <summary>
        /// Fixed: Fires initialization on a clean thread-pool thread
        /// without blocking MonoGame's main startup thread.
        /// </summary>
        public void LoadUI(string xmlPath, string cssPath)
        {
            Task.Run(async () =>
            {
                try
                {
                    if (!File.Exists(xmlPath) || !File.Exists(cssPath))
                    {
                        System.Diagnostics.Debug.WriteLine("[Vista UI] Critical Error: XML or CSS file not found.");
                        return;
                    }

                    await LoadUIAsync(xmlPath, cssPath).ConfigureAwait(false);
                    System.Diagnostics.Debug.WriteLine("[Vista UI] UI Layout Loaded Successfully.");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Vista UI Critical Crash]: {ex}");
                }
            });
        }

        public async Task LoadUIAsync(string xmlPath, string cssPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(xmlPath));
            string xml = await File.ReadAllTextAsync(xmlPath).ConfigureAwait(false);
            string css = await File.ReadAllTextAsync(cssPath).ConfigureAwait(false);
            await LoadTextAsync(xml, css, folder).ConfigureAwait(false);
        }

        /// <summary>Loads a document from text; <paramref name="folder"/> is where its image paths start.</summary>
        public async Task LoadTextAsync(string xml, string css, string folder)
        {
            DocumentFolder = folder;
            string cssContent = UICssRewriter.Rewrite(css);
            string xmlContent = RewriteStyleAttributes(xml);

            // ConfigureAwait(false) prevents deadlocking on the game's main synchronization loop
            IDocument document = await _context.OpenAsync(req => req.Content($"<style>{BaseCss}\n{cssContent}</style>{xmlContent}"))
                                               .ConfigureAwait(false);
            if (document.Body == null) return;

            var keyframes = new Dictionary<string, Keyframes>();
            foreach (IStyleSheet sheet in document.StyleSheets)
                if (sheet is ICssStyleSheet styles)
                    foreach (ICssRule rule in styles.Rules)
                        if (rule is ICssKeyframesRule frames) keyframes[frames.Name] = Keyframes.From(frames);
            var variables = new Dictionary<string, string>();
            var rootStyle = document.DefaultView?.GetStyleCollection().ComputeCascadedStyle(document.DocumentElement);
            if (rootStyle != null)
                foreach (ICssProperty property in rootStyle)
                    if (property.Name.StartsWith("--") && !property.Name.StartsWith("--v-")) variables[property.Name] = property.Value;

            // Build the whole tree before publishing it, so the game thread never sees half of it.
            var views = new Dictionary<IElement, UIElement>();
            UIElement root = BuildTree(document.Body, null, views, null);
            foreach (UIElement view in views.Values) view.Manager = this;
            _keyframes = keyframes;
            _rootVariables = variables;
            lock (_views)
            {
                _views.Clear();
                foreach (var pair in views) _views[pair.Key] = pair.Value;
            }
            Document = document;
            RootView = root;
            _needsMount = true;
        }

        private static string RewriteStyleAttributes(string xml) =>
            System.Text.RegularExpressions.Regex.Replace(xml, "style=\"([^\"]*)\"", match =>
            {
                string rewritten = UICssRewriter.Rewrite("{" + match.Groups[1].Value + "}");
                return "style=\"" + rewritten.Substring(1, rewritten.Length - 2) + "\"";
            });

        /// <summary><see cref="LoadTextAsync"/> on the calling thread (blocking), for the editor's preview.</summary>
        public void LoadText(string xml, string css, string folder)
        {
            Task.Run(() => LoadTextAsync(xml, css, folder)).GetAwaiter().GetResult();
            Loaded?.Invoke();
        }

        /// <summary>Lays out and draws for this size instead of the device's viewport.</summary>
        public Point? ViewSize { get; set; }

        /// <summary>
        /// For a still preview, with <see cref="UIMotion.Reduced"/> set: endless animations show this moment instead of
        /// their first frame (which is often invisible).
        /// </summary>
        public float? PreviewTime { get; set; }

        /// <summary>
        /// Every element whose box is under a point (canvas units), front first, including ones that let clicks through or
        /// can't be seen: for editors. <see cref="ElementAt"/> is the game's hit test.
        /// </summary>
        public List<UIElement> Pick(Vector2 point)
        {
            var found = new List<UIElement>();
            RootView?.Pick(point, found);
            return found;
        }

        internal Keyframes FindKeyframes(string name) => name != null && _keyframes.TryGetValue(name, out var frames) ? frames : null;
        internal string RootVariable(string name) => _rootVariables.TryGetValue(name, out string value) ? value : null;

        /// <summary>
        /// Loads the document on the calling thread (blocking). AngleSharp runs on the thread pool,
        /// so this is safe from the game thread. Throws when a file is missing.
        /// </summary>
        public void Load(string xmlPath, string cssPath)
        {
            if (!File.Exists(xmlPath)) throw new FileNotFoundException("Vista UI document not found", xmlPath);
            if (!File.Exists(cssPath)) throw new FileNotFoundException("Vista UI stylesheet not found", cssPath);
            Task.Run(() => LoadUIAsync(xmlPath, cssPath)).GetAwaiter().GetResult();
            Loaded?.Invoke();
        }

        internal static UIElement BuildTree(IElement element, UIElement parent, Dictionary<IElement, UIElement> views,
                                           Dictionary<IElement, UIElement> reuse)
        {
            UIElement node = null;
            if (reuse != null && reuse.TryGetValue(element, out node))
            {
                node.Parent = parent;
                node.Children.Clear();
            }
            node ??= new UIElement(element, parent);
            views[element] = node;

            foreach (var childElement in element.Children)
                node.Children.Add(BuildTree(childElement, node, views, reuse));

            return node;
        }

        /// <summary>
        /// Rebuilds the visual tree after elements were added, removed or moved in <see cref="Document"/>.
        /// Existing elements keep their animation state; the changed elements are restyled.
        /// </summary>
        public void Refresh()
        {
            if (Document?.Body == null) return;
            var views = new Dictionary<IElement, UIElement>();
            UIElement root;
            lock (_views)
            {
                root = BuildTree(Document.Body, null, views, _views);
                _views.Clear();
                foreach (var pair in views) _views[pair.Key] = pair.Value;
            }
            foreach (UIElement view in views.Values) view.Manager = this;
            _needsMount = true;
            // Selectors like :nth-child or :empty may now match differently: restyle everything
            // (cheap enough for an explicit, occasional call).
            root.MarkSubtreeDirty();
            RootView = root;
        }

        /// <summary>Restyles <paramref name="element"/> and its descendants on the next update.</summary>
        public void Invalidate(IElement element)
        {
            UIElement view = Find(element);
            if (view != null) view.MarkSubtreeDirty();
        }

        /// <summary>Restyles every element on the next update.</summary>
        public void InvalidateAll() => RootView?.MarkSubtreeDirty();

        public UIElement Find(IElement element)
        {
            if (element == null) return null;
            lock (_views) return _views.TryGetValue(element, out var view) ? view : null;
        }

        /// <summary>The visual element for the first match of <paramref name="selector"/>, or null.</summary>
        public UIElement Get(string selector) => Find(Query(selector));

        /// <summary>The first DOM element matching <paramref name="selector"/>, or null.</summary>
        public IElement Query(string selector) => Document?.QuerySelector(selector);

        public IEnumerable<IElement> QueryAll(string selector) =>
            (IEnumerable<IElement>)Document?.QuerySelectorAll(selector) ?? Array.Empty<IElement>();

        /// <summary>Adds or removes a class on every match of <paramref name="selector"/> and restyles them.</summary>
        public void SetClass(string selector, string className, bool enabled)
        {
            foreach (IElement element in QueryAll(selector)) SetClass(element, className, enabled);
        }

        public void SetClass(IElement element, string className, bool enabled)
        {
            if (element == null || element.ClassList.Contains(className) == enabled) return;
            if (enabled) element.ClassList.Add(className);
            else element.ClassList.Remove(className);
            Invalidate(element);
        }

        public void SetVariable(string selector, string attribute, string value)
        {
            var target = Document?.QuerySelector(selector);
            if (target == null) return;
            target.SetAttribute(attribute, value);
            Invalidate(target);
        }

        /// <summary>
        /// Replaces the text content of the first element matching <paramref name="selector"/>.
        /// Use for live-updating values like fps numbers each frame.
        /// </summary>
        public void SetText(string selector, string text)
        {
            var target = Document?.QuerySelector(selector);
            if (target != null && target.TextContent != text) target.TextContent = text;
        }

        /// <summary>
        /// Topmost visible element under a viewport-pixel position that accepts pointer events
        /// (<c>pointer-events: none</c> lets clicks through). Use <c>DomNode.Closest(".button")</c>
        /// to find the interactive ancestor.
        /// </summary>
        public UIElement ElementAt(Point viewportPosition)
        {
            if (RootView == null) return null;
            return RootView.HitTest(new Vector2(viewportPosition.X / Scale, viewportPosition.Y / Scale));
        }

        /// <summary>The host's mouse for the next <see cref="Update"/>, in viewport pixels.</summary>
        public void SetPointer(Vector2 viewportPosition, bool down, int wheel, bool active)
        {
            _pointerViewport = viewportPosition;
            _pointerDown = down;
            _wheel = wheel;
            _pointerActive = active;
        }

        public void Update(GameTime gameTime)
        {
            UIElement root = RootView;
            if (root == null) return;

            Rectangle viewport = ViewSize is Point view ? new Rectangle(0, 0, view.X, view.Y) : _graphicsDevice.Viewport.Bounds;
            Scale = ReferenceHeight > 0 ? Math.Max(0.01f, viewport.Height / ReferenceHeight) : 1f;
            CanvasSize = new Vector2(viewport.Width / Scale, viewport.Height / Scale);
            var canvas = new Vector4(0, 0, CanvasSize.X, CanvasSize.Y);
            float dt = gameTime == null ? 0f : Math.Min(0.1f, (float)gameTime.ElapsedGameTime.TotalSeconds);
            Time += UIMotion.Reduced ? 0 : dt;

            if (_needsMount)
            {
                root.CalculateLayout(canvas, 1f, 0f);
                Mount();
                root = RootView;
                root.CalculateLayout(canvas, 1f, 0f);
            }
            UpdatePointer(root);
            ResetMotion(root);
            foreach (UIElement element in _mounted)
                foreach (UIComponent component in element.Components)
                    component.Update(dt);
            if (TreeChanged) { TreeChanged = false; Refresh(); }
            RootView.CalculateLayout(canvas, 1f, dt);
        }

        /// <summary>Size of the canvas in UI units.</summary>
        public Vector2 CanvasSize { get; private set; }
        /// <summary>Seconds this document has been running (stops with reduced motion).</summary>
        public float Time { get; private set; }

        private static void ResetMotion(UIElement element)
        {
            element.MotionTransform = UITransform.Identity;
            element.MotionOpacity = 1f;
            element.MotionBlur = 0f;
            foreach (UIElement child in element.Children) ResetMotion(child);
        }

        private void Mount()
        {
            _needsMount = false;
            var all = new List<UIElement>();
            Collect(RootView, all);
            // Elements that left the tree lose their components; the ones that stay keep theirs.
            for (int i = _mounted.Count - 1; i >= 0; i--)
                if (!all.Contains(_mounted[i])) Unmount(i);
            foreach (UIElement element in all)
            {
                if (element.Components != null) continue;
                List<UIComponent> components = UIComponents.Create(element.DomNode);
                if (components == null) continue;
                element.Components = components;
                _mounted.Add(element);
                foreach (UIComponent component in components) component.Mount(element, this);
            }
            if (TreeChanged) { TreeChanged = false; Refresh(); Mount(); }
        }

        private void Unmount(int index)
        {
            foreach (UIComponent component in _mounted[index].Components) component.Unmount();
            _mounted[index].Components = null;
            _mounted.RemoveAt(index);
        }

        private static void Collect(UIElement element, List<UIElement> into)
        {
            into.Add(element);
            foreach (UIElement child in element.Children) Collect(child, into);
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  POINTER AND FOCUS
        ////////////////////////////////////////////////////////////////////////////////

        private static bool IsInteractive(IElement e) =>
            e.LocalName is "button" or "a" || e.HasAttribute("data-hover") || e.HasAttribute("data-use") || e.HasAttribute("data-focus");

        private void UpdatePointer(UIElement root)
        {
            Vector2 position = _pointerViewport / Scale;
            Pointer.Delta = position - Pointer.Position;
            Pointer.Position = position;
            Pointer.Pressed = _pointerDown && !Pointer.Down;
            Pointer.Released = !_pointerDown && Pointer.Down;
            Pointer.Down = _pointerDown;
            Pointer.Wheel = _pointerActive ? _wheel : 0;
            Pointer.Active = _pointerActive;

            var chain = new HashSet<UIElement>();
            for (UIElement e = _pointerActive ? root.HitTest(position) : null; e != null; e = e.Parent) chain.Add(e);
            var left = new List<UIElement>();
            foreach (UIElement e in Pointer.Hovered)
                if (!chain.Contains(e)) left.Add(e);
            foreach (UIElement e in left)
            {
                Pointer.Hovered.Remove(e);
                Hover(e, false);
            }
            foreach (UIElement e in chain)
                if (Pointer.Hovered.Add(e)) Hover(e, true);

            // The mouse takes over from the keyboard focus when it moves.
            if (Pointer.Delta.LengthSquared() > 4 && Focused != null) Focus(null);

            if (Pointer.Pressed && _pointerActive)
            {
                _pressed = null;
                foreach (UIElement e in chain)
                {
                    if (_pressed == null || e.Parent == _pressed || IsDescendant(e, _pressed)) _pressed = e;
                    e.Components?.ForEach(c => c.Press());
                    if (IsInteractive(e.DomNode)) SetClass(e.DomNode, "v-active", true);
                }
            }
            if (Pointer.Released)
            {
                foreach (UIElement e in chain)
                {
                    e.Components?.ForEach(c => c.Release());
                    if (IsInteractive(e.DomNode)) SetClass(e.DomNode, "v-active", false);
                }
                if (_pressed != null && chain.Contains(_pressed)) Click(_pressed);
                _pressed = null;
            }
        }

        private static bool IsDescendant(UIElement element, UIElement of)
        {
            for (UIElement e = element.Parent; e != null; e = e.Parent)
                if (e == of) return true;
            return false;
        }

        private void Hover(UIElement element, bool over)
        {
            if (element.Components != null)
                foreach (UIComponent component in element.Components)
                    if (over) component.Enter(); else component.Leave();
            if (!IsInteractive(element.DomNode)) return;
            SetClass(element.DomNode, "v-hover", over);
            if (!over) SetClass(element.DomNode, "v-active", false);
        }

        private void Click(UIElement target)
        {
            for (UIElement e = target; e != null; e = e.Parent) e.Components?.ForEach(c => c.Click());
            Clicked?.Invoke(target.DomNode);
        }

        public void Focus(UIElement element)
        {
            if (Focused == element) return;
            if (Focused != null) SetClass(Focused.DomNode, "v-focus", false);
            Focused = element;
            if (element == null) return;
            SetClass(element.DomNode, "v-focus", true);
            for (UIElement e = element.Parent; e != null; e = e.Parent)
                e.Components?.ForEach(c => (c as IScrollsIntoView)?.ScrollIntoView(element));
        }

        /// <summary>Moves the focus to the nearest <c>[data-focus]</c> element that way ((0,1) = down).</summary>
        public void MoveFocus(Vector2 direction)
        {
            var candidates = new List<UIElement>();
            foreach (IElement node in QueryAll("[data-focus]"))
                if (Find(node) is { IsVisible: true } view) candidates.Add(view);
            if (candidates.Count == 0) return;
            if (Focused == null || !candidates.Contains(Focused)) { Focus(candidates[0]); return; }
            Vector2 from = Focused.Position + Focused.Size * 0.5f;
            UIElement best = null;
            float bestScore = float.MaxValue;
            foreach (UIElement candidate in candidates)
            {
                Vector2 to = candidate.Position + candidate.Size * 0.5f - from;
                float along = Vector2.Dot(to, direction);
                if (candidate == Focused || along <= 1) continue;
                float score = along + Math.Abs(to.X * direction.Y - to.Y * direction.X) * 2;
                if (score < bestScore) { best = candidate; bestScore = score; }
            }
            if (best != null) Focus(best);
        }

        /// <summary>Enter or gamepad A on the focused element.</summary>
        public void ActivateFocused()
        {
            if (Focused != null) Click(Focused);
        }

        /// <summary>The component of the first element matching <paramref name="selector"/>.</summary>
        public T Component<T>(string selector) where T : UIComponent => Get(selector)?.Component<T>();

        ////////////////////////////////////////////////////////////////////////////////
        //  DRAW
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Renders what needs a texture first. Call before anything is drawn to the back buffer.</summary>
        public void Prepare(UIRenderer renderer)
        {
            UIElement root = RootView;
            if (root == null) return;
            UIElement backdrop = Get("[data-backdrop]");
            float blur = 0;
            foreach (IElement node in QueryAll("[data-glass]"))
                blur = Math.Max(blur, Find(node)?.Style?.BackdropBlur ?? 0);
            if (backdrop is { IsVisible: true } && blur > 0 && OnCanvas(backdrop))
                renderer.PrepareBackdrop(backdrop, blur, Scale, CanvasSize);
            PrepareBlurred(renderer, root);
        }

        private bool OnCanvas(UIElement e) =>
            e.Position.Y < CanvasSize.Y && e.Position.Y + e.Size.Y > 0 && e.Position.X < CanvasSize.X && e.Position.X + e.Size.X > 0;

        private void PrepareBlurred(UIRenderer renderer, UIElement element)
        {
            if (!element.IsVisible) return;
            if (element.EffectiveBlur > 0.5f)
            {
                if (OnCanvas(element)) renderer.PrepareBlur(element, Scale, CanvasSize);
                return;
            }
            foreach (UIElement child in element.Children) PrepareBlurred(renderer, child);
        }

        public void Draw(UIRenderer renderer)
        {
            UIElement root = RootView;
            if (root == null) return;
            renderer.Begin(Scale, CanvasSize);
            root.Draw(renderer);
            renderer.End();
        }

        public void Dispose()
        {
            for (int i = _mounted.Count - 1; i >= 0; i--) Unmount(i);
            _context?.Dispose();
            _context = null;
        }
    }

    /// <summary>A component that can bring one of its descendants into view.</summary>
    public interface IScrollsIntoView
    {
        void ScrollIntoView(UIElement element);
    }
}
