using System;
using AngleSharp.Dom;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>Scrolls its children: wheel, drag, and <see cref="ScrollTo"/>. Shows a thin progress bar.</summary>
    public sealed class ScrollView : UIComponent, IScrollsIntoView
    {
        private float _target, _offset;
        private bool _dragging;

        public float Offset => _offset;
        public float Maximum { get; private set; }
        public void ScrollTo(float y, bool jump = false)
        {
            _target = MathHelper.Clamp(y, 0, Maximum);
            if (jump) _offset = _target;
        }
        public void ScrollBy(float y) => ScrollTo(_target + y);

        public void ScrollIntoView(UIElement element)
        {
            float top = element.Position.Y - Element.Position.Y + _offset;
            if (top - 160 < _target) ScrollTo(top - 160);
            else if (top + element.Size.Y + 80 > _target + Element.Size.Y) ScrollTo(top + element.Size.Y + 80 - Element.Size.Y);
        }

        protected override void OnUpdate(float dt)
        {
            float bottom = 0;
            foreach (UIElement child in Element.Children)
                bottom = Math.Max(bottom, child.Position.Y + child.Size.Y - Element.Position.Y + _offset);
            Maximum = Math.Max(0, bottom - Element.Size.Y);

            UIPointer p = UI.Pointer;
            if (p.Wheel != 0 && IsHovered) _target -= p.Wheel * Number("step", 180);
            if (p.Pressed && IsHovered) _dragging = true;
            if (!p.Down) _dragging = false;
            if (_dragging && !Flag("nodrag") && Math.Abs(p.Delta.Y) < 200) _target -= p.Delta.Y;
            _target = MathHelper.Clamp(_target, 0, Maximum);
            _offset = MathHelper.Lerp(_offset, _target, UIMotion.Damp(11, dt));
            if (Math.Abs(_offset - _target) < 0.4f) _offset = _target;
            Element.ScrollOffset = new Vector2(0, _offset);
        }

        protected override void OnDrawOver(UIRenderer r)
        {
            if (Maximum <= 0) return;
            r.Rect(Element.Position.X, Element.Position.Y + Element.Size.Y - 3, Element.Size.X * (_offset / Maximum), 3,
                   UIStyles.ParseColorVector(Text("color", "#27d3ff")), Element.EffectiveOpacity);
        }
    }

    /// <summary>An endless row of its children (give them <c>left: 0</c>): <c>speed</c> (UI units a second), <c>gap</c>.</summary>
    public sealed class Marquee : UIComponent
    {
        private float _offset, _pace = 1;

        protected override void OnUpdate(float dt)
        {
            float gap = Number("gap", 48), total = 0;
            foreach (UIElement child in Element.Children) total += child.Size.X + gap;
            if (total <= 0) return;
            _pace = MathHelper.Lerp(_pace, IsHovered ? 0.3f : 1, UIMotion.Damp(6, dt));
            if (!UIMotion.Reduced) _offset = (_offset + Number("speed", 70) * _pace * dt) % total;
            float x = 0;
            foreach (UIElement child in Element.Children)
            {
                float at = x - _offset;
                if (at + child.Size.X < 0) at += total;
                child.RuntimeOffset = new Vector2(at, 0);
                x += child.Size.X + gap;
            }
        }
    }

    /// <summary>Items grow near the mouse. Clicking one selects it (class <c>selected</c>).</summary>
    public sealed class Dock : UIComponent
    {
        public int Selected { get; private set; }
        public event Action<int> Changed;

        public void Select(int index)
        {
            if (index < 0 || index >= Element.Children.Count) return;
            Selected = index;
            for (int i = 0; i < Element.Children.Count; i++) UI.SetClass(Element.Children[i].DomNode, "selected", i == index);
            Changed?.Invoke(index);
        }

        protected override void OnClick()
        {
            for (int i = 0; i < Element.Children.Count; i++)
            {
                UIElement child = Element.Children[i];
                if (UI.Focused == child || UI.Pointer.Hovered.Contains(child)) { Select(i); return; }
            }
        }

        protected override void OnUpdate(float dt)
        {
            foreach (UIElement child in Element.Children)
            {
                Vector2 centre = child.Position + child.Size * 0.5f;
                float near = UI.Focused == child ? 1
                    : UI.Pointer.Active && MathF.Abs(UI.Pointer.Position.Y - centre.Y) < 90
                        ? MathF.Max(0, 1 - MathF.Abs(UI.Pointer.Position.X - centre.X) / Number("range", 180)) : 0;
                UITransform t = child.MotionTransform;
                t.ScaleX *= 1 + near * 0.18f;
                t.ScaleY *= 1 + near * 0.18f;
                t.Y -= near * 10;
                child.MotionTransform = t;
            }
        }
    }

    /// <summary>A value from 0 to 1, dragged with the mouse or nudged while focused: <c>value</c>, <c>color</c>.</summary>
    public sealed class Slider : UIComponent
    {
        private bool _dragging;
        private float _value;

        public float Value
        {
            get => _value;
            set
            {
                value = MathHelper.Clamp(value, 0, 1);
                if (value == _value) return;
                _value = value;
                Changed?.Invoke(value);
            }
        }
        public event Action<float> Changed;

        protected override void OnMount() => _value = Number("value", 0.5f);

        protected override void OnPress() => _dragging = true;

        protected override void OnUpdate(float dt)
        {
            if (!UI.Pointer.Down) _dragging = false;
            if (_dragging) Value = LocalPointer.X;
        }

        protected override void OnDraw(UIRenderer r)
        {
            r.SetWorld(Element);
            Vector4 accent = UIStyles.ParseColorVector(Text("color", "#6d4bff"));
            float alpha = Element.EffectiveOpacity, y = Element.Position.Y + Element.Size.Y * 0.5f - 3;
            float x = Element.Position.X, w = Element.Size.X;
            r.Fill(new Vector4(x, y, w, 6), new Vector4(3), new Vector4(1, 1, 1, 0.14f), alpha);
            r.Fill(new Vector4(x, y, Math.Max(6, w * _value), 6), new Vector4(3), accent, alpha);
            float knob = IsHovered || _dragging ? 22 : 18;
            r.Fill(new Vector4(x + w * _value - knob / 2, y + 3 - knob / 2, knob, knob), new Vector4(knob / 2), Vector4.One, alpha);
        }
    }

    /// <summary>A dissolve covers the screen, an action runs, and it uncovers again (<c>Shaders/UI/Dissolve.fx</c>).</summary>
    public sealed class PageTransition : UIComponent
    {
        private float _progress = -1;
        private Action _middle;

        public bool Running => _progress >= 0;

        public void Run(Action middle)
        {
            if (Running) return;
            _middle = middle;
            _progress = 0;
        }

        /// <summary>Starts covered and only uncovers.</summary>
        public void Open()
        {
            _middle = null;
            _progress = 1;
        }

        protected override void OnUpdate(float dt)
        {
            if (_progress < 0) return;
            _progress += UIMotion.Reduced ? 2 : dt / 0.55f;
            if (_progress >= 1 && _middle != null)
            {
                Action middle = _middle;
                _middle = null;
                _progress = 1;
                middle();
            }
            if (_progress >= 2) _progress = -1;
        }

        protected override void OnDrawOver(UIRenderer r)
        {
            if (_progress < 0 || r.Effect("Dissolve") is not Effect effect) return;
            effect.Parameters["Progress"]?.SetValue(_progress);
            effect.Parameters["Size"]?.SetValue(Element.Size);
            effect.Parameters["ColorA"]?.SetValue(UIStyles.ParseColorVector(Text("color", "#07080d")));
            effect.Parameters["ColorB"]?.SetValue(UIStyles.ParseColorVector(Text("edge", "#6d4bff")));
            r.SetWorld(Element);
            r.ShaderQuad(effect, new Vector4(Element.Position, Element.Size.X, Element.Size.Y), Color.White);
        }
    }

    /// <summary>One ring that slides to the focused element.</summary>
    public sealed class FocusRing : UIComponent
    {
        private Spring2 _position, _size;
        private float _alpha;

        protected override void OnUpdate(float dt)
        {
            UIElement focused = UI.Focused;
            if (focused != null)
            {
                Vector2 position = focused.Position - new Vector2(5), size = focused.Size + new Vector2(10);
                if (_alpha < 0.05f) { _position.X.Value = position.X; _position.Y.Value = position.Y; _size.X.Value = size.X; _size.Y.Value = size.Y; }
                _position.Step(position, dt, 300, 30);
                _size.Step(size, dt, 300, 30);
            }
            _alpha = MathHelper.Lerp(_alpha, focused != null ? 1 : 0, UIMotion.Damp(12, dt));
        }

        protected override void OnDrawOver(UIRenderer r)
        {
            if (_alpha < 0.02f) return;
            r.SetWorld(Element);
            float radius = Math.Min(24, _size.Value.Y * 0.5f);
            r.Border(new Vector4(_position.Value, _size.Value.X, _size.Value.Y), new Vector4(radius), 2,
                     UIStyles.ParseColorVector(Text("color", "#27d3ff")), _alpha);
        }
    }
}
