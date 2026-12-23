using System;
using System.Collections.Generic;
using System.Globalization;
using AngleSharp.Dom;
using Microsoft.Xna.Framework;

namespace Vista
{
    /// <summary>The mouse (or a finger of it) over one document, in UI units.</summary>
    public sealed class UIPointer
    {
        public Vector2 Position, Delta;
        /// <summary>The button is held; went down this frame; came up this frame.</summary>
        public bool Down, Pressed, Released;
        /// <summary>Scroll wheel notches this frame (positive = up).</summary>
        public int Wheel;
        /// <summary>False when the mouse isn't this layer's (outside it, or a layer above took it).</summary>
        public bool Active;
        /// <summary>The element under the mouse and its ancestors.</summary>
        public readonly HashSet<UIElement> Hovered = new HashSet<UIElement>();
    }

    /// <summary>
    /// Behaviour of one element: either a custom tag (<c>&lt;aurora-bg&gt;</c>) or a behaviour added with
    /// <c>data-use="tilt reveal"</c>. Mounted on the game thread at the first update after a load.
    /// Attributes are read as <c>name</c> or <c>data-name</c>.
    /// </summary>
    public abstract class UIComponent
    {
        public UIElement Element { get; private set; }
        public UIManager UI { get; private set; }
        /// <summary>Set when the component threw: it is left alone from then on.</summary>
        internal bool Failed;

        /// <summary>Under the mouse, or holding the keyboard or gamepad focus.</summary>
        protected bool IsHovered => UI.Pointer.Hovered.Contains(Element) || UI.Focused == Element;

        /// <summary>The mouse inside the element, 0..1 on each axis.</summary>
        protected Vector2 LocalPointer
        {
            get
            {
                Vector2 size = Vector2.Max(Element.Size, Vector2.One);
                return (Element.ToLocal(UI.Pointer.Position) - Element.Position) / size;
            }
        }

        public string Text(string name, string fallback = "") =>
            Element.DomNode.GetAttribute(name) ?? Element.DomNode.GetAttribute("data-" + name) ?? fallback;

        protected float Number(string name, float fallback) =>
            float.TryParse(Text(name, null), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : fallback;

        protected bool Flag(string name) => Text(name, null) is { } value && value != "false";

        /// <summary>The colours of an attribute or CSS variable list ("#5b2bff #00d1ff"), or the fallback.</summary>
        protected Vector4[] Colors(string name, string fallback)
        {
            string text = Element.Variable("--" + name) ?? Text(name, null) ?? fallback;
            string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var result = new Vector4[parts.Length];
            for (int i = 0; i < parts.Length; i++) result[i] = UIStyles.ParseColorVector(parts[i]);
            return result;
        }

        /// <summary>Appends a child element; the visual tree is rebuilt after mounting.</summary>
        protected IElement AddChild(string tag, string cssClass)
        {
            IElement child = UI.Document.CreateElement(tag);
            if (cssClass != null) child.ClassName = cssClass;
            Element.DomNode.AppendChild(child);
            UI.TreeChanged = true;
            return child;
        }

        internal void Mount(UIElement element, UIManager ui)
        {
            Element = element;
            UI = ui;
            Run(OnMount);
        }

        internal void Update(float dt) { if (!Failed) Run(() => OnUpdate(dt)); }
        internal void Draw(UIRenderer r) { if (!Failed) Run(() => OnDraw(r)); }
        internal void DrawOver(UIRenderer r) { if (!Failed) Run(() => OnDrawOver(r)); }
        internal void Enter() { if (!Failed) Run(OnPointerEnter); }
        internal void Leave() { if (!Failed) Run(OnPointerLeave); }
        internal void Press() { if (!Failed) Run(OnPress); }
        internal void Release() { if (!Failed) Run(OnRelease); }
        internal void Click() { if (!Failed) Run(OnClick); }
        internal void Unmount() { if (!Failed) Run(OnUnmount); }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                Failed = true;
                UIManager.Log?.Invoke($"Vista: component {GetType().Name} on <{Element.DomNode.LocalName}> switched off: {ex.Message}");
            }
        }

        protected virtual void OnMount() { }
        protected virtual void OnUpdate(float dt) { }
        /// <summary>Between the element's background and its children.</summary>
        protected virtual void OnDraw(UIRenderer r) { }
        /// <summary>After the children.</summary>
        protected virtual void OnDrawOver(UIRenderer r) { }
        protected virtual void OnPointerEnter() { }
        protected virtual void OnPointerLeave() { }
        protected virtual void OnPress() { }
        protected virtual void OnRelease() { }
        protected virtual void OnClick() { }
        protected virtual void OnUnmount() { }
    }

    /// <summary>The components documents can use: tags and <c>data-use</c> behaviours.</summary>
    public static class UIComponents
    {
        private static readonly Dictionary<string, Func<UIComponent>> Tags = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Func<UIComponent>> Behaviours = new(StringComparer.OrdinalIgnoreCase);

        static UIComponents() => ComponentLibrary.Register();

        public static void Register(string tag, Func<UIComponent> create) => Tags[tag] = create;
        public static void RegisterBehaviour(string name, Func<UIComponent> create) => Behaviours[name] = create;

        internal static List<UIComponent> Create(IElement element)
        {
            List<UIComponent> result = null;
            if (Tags.TryGetValue(element.LocalName, out var tag)) (result ??= new()).Add(tag());
            string use = element.GetAttribute("data-use");
            if (use != null)
                foreach (string name in use.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    if (Behaviours.TryGetValue(name, out var behaviour)) (result ??= new()).Add(behaviour());
                    else UIManager.Log?.Invoke($"Vista: no behaviour '{name}'");
            return result;
        }
    }
}
