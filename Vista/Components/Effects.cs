using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>
    /// A rectangle painted by a pixel shader (<c>&lt;aurora-bg colors="..." speed="0.4" intensity="1"&gt;</c>), rounded
    /// like the element. Scripts may change <see cref="Shader"/>, <see cref="Speed"/> and <see cref="Intensity"/>.
    /// </summary>
    public sealed class ShaderSurface : UIComponent
    {
        private readonly string _defaultColors;
        private Vector2 _mouse = new Vector2(0.5f, 0.35f);
        private float _time;

        public string Shader { get; set; }
        public float Speed { get; set; } = 1;
        public float Intensity { get; set; } = 1;
        /// <summary>Turns the colours around the colour wheel, 0..1.</summary>
        public float Hue { get; set; }
        /// <summary>Up to three colours; null = the element's <c>colors</c>.</summary>
        public Vector4[] Palette { get; set; }

        public ShaderSurface(string shader, string defaultColors)
        {
            Shader = shader;
            _defaultColors = defaultColors;
        }

        protected override void OnMount()
        {
            Speed = Number("speed", 1);
            Intensity = Number("intensity", 1);
        }

        protected override void OnUpdate(float dt)
        {
            // Wrapped, or shaders get jerky after hours.
            if (!UIMotion.Reduced) _time = (_time + dt * Speed) % 3600f;
            Vector2 target = UI.Pointer.Active ? Vector2.Clamp(LocalPointer, Vector2.Zero, Vector2.One) : new Vector2(0.5f, 0.35f);
            _mouse = Vector2.Lerp(_mouse, target, UIMotion.Damp(4, dt));
        }

        protected override void OnDraw(UIRenderer r)
        {
            Effect effect = r.Effect(Shader);
            if (effect == null) return;
            Vector4[] colors = Palette ?? Colors("colors", _defaultColors);
            Vector4 Pick(int i) => RotateHue(colors[Math.Min(i, colors.Length - 1)], Hue);
            effect.Parameters["Time"]?.SetValue(_time);
            effect.Parameters["Size"]?.SetValue(Element.Size);
            effect.Parameters["Mouse"]?.SetValue(_mouse);
            effect.Parameters["ColorA"]?.SetValue(Pick(0));
            effect.Parameters["ColorB"]?.SetValue(Pick(1));
            effect.Parameters["ColorC"]?.SetValue(Pick(2));
            effect.Parameters["Intensity"]?.SetValue(Intensity);
            effect.Parameters["Radii"]?.SetValue(Element.Radii);
            r.SetWorld(Element);
            r.ShaderQuad(effect, new Vector4(Element.Position, Element.Size.X, Element.Size.Y), Color.White * Element.EffectiveOpacity);
        }

        private static Vector4 RotateHue(Vector4 color, float turns)
        {
            if (turns == 0) return color;
            var axis = Vector3.Normalize(Vector3.One);
            var rgb = Vector3.Transform(new Vector3(color.X, color.Y, color.Z),
                                        Matrix.CreateFromAxisAngle(axis, turns * MathHelper.TwoPi));
            return new Vector4(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One), color.W);
        }
    }

    /// <summary>Lights drawn by UIFx.fx, clipped to the element's rounded box.</summary>
    internal static class Glows
    {
        public const float Spot = 0, Ring = 1, Border = 2;

        public static void Draw(UIRenderer r, UIElement element, float mode, Vector2 center, float range, float phase, Vector4 color)
        {
            Effect effect = r.Effect("UIFx");
            if (effect == null || color.W <= 0.003f) return;
            effect.Parameters["Size"]?.SetValue(element.Size);
            effect.Parameters["Radii"]?.SetValue(element.Radii);
            effect.Parameters["Mode"]?.SetValue(mode);
            effect.Parameters["Center"]?.SetValue(center);
            effect.Parameters["Range"]?.SetValue(range);
            effect.Parameters["Phase"]?.SetValue(phase);
            r.SetWorld(element);
            r.ShaderQuad(effect, new Vector4(element.Position, element.Size.X, element.Size.Y),
                         UIStyles.Premultiply(color, element.EffectiveOpacity));
        }
    }

    /// <summary>Fade, rise and unblur when scrolled into view: <c>data-delay</c> (ms), <c>data-from="up|down|left|right|scale"</c>.</summary>
    public sealed class Reveal : UIComponent
    {
        private float _elapsed;

        public void Restart() => _elapsed = 0;

        protected override void OnUpdate(float dt)
        {
            bool inView = Element.Position.Y < UI.CanvasSize.Y * 0.9f && Element.Position.Y + Element.Size.Y > 0;
            if (_elapsed > 0 || inView) _elapsed += UIMotion.Reduced ? 1000 : dt;
            float t = (_elapsed - Number("delay", 0) / 1000f) / 0.7f;
            float p = Easing.Out.Apply(t);
            Element.MotionOpacity *= MathHelper.Clamp(t * 1.6f, 0, 1);
            if (p >= 1) return;
            UITransform transform = Element.MotionTransform;
            float away = 1 - p;
            switch (Text("from", "up"))
            {
                case "down": transform.Y -= away * 50; break;
                case "left": transform.X -= away * 70; break;
                case "right": transform.X += away * 70; break;
                case "scale": transform.ScaleX *= 1 - away * 0.12f; transform.ScaleY *= 1 - away * 0.12f; break;
                default: transform.Y += away * 50; break;
            }
            Element.MotionTransform = transform;
            if (t > 0 && Flag("blur")) Element.MotionBlur += away * 8;
        }
    }

    /// <summary>3D tilt towards the mouse with a moving highlight, on a spring: <c>data-tilt</c> degrees.</summary>
    public sealed class Tilt : UIComponent
    {
        private Spring2 _lean;
        private Spring _lift;
        private Vector2 _at = new Vector2(0.5f);

        protected override void OnUpdate(float dt)
        {
            bool over = IsHovered;
            if (over) _at = UI.Focused == Element ? new Vector2(0.65f, 0.35f) : Vector2.Clamp(LocalPointer, Vector2.Zero, Vector2.One);
            Vector2 lean = _lean.Step(over ? _at - new Vector2(0.5f) : Vector2.Zero, dt, 190, 20);
            float lift = _lift.Step(over ? 1 : 0, dt, 220, 24);
            float degrees = Number("tilt", 9);
            UITransform t = Element.MotionTransform;
            t.RotateY += lean.X * degrees * 2;
            t.RotateX -= lean.Y * degrees * 2;
            t.Perspective = Number("perspective", 900);
            t.ScaleX *= 1 + lift * 0.025f;
            t.ScaleY *= 1 + lift * 0.025f;
            t.Y -= lift * 6;
            Element.MotionTransform = t;
        }

        protected override void OnDrawOver(UIRenderer r) =>
            Glows.Draw(r, Element, Glows.Spot, _at * Element.Size, Element.Size.X * 0.8f, 0,
                       new Vector4(1, 1, 1, 0.09f * MathHelper.Clamp(_lift.Value, 0, 1)));
    }

    /// <summary>A radial light follows the mouse inside the element: <c>data-color</c>, <c>data-range</c>.</summary>
    public sealed class Spotlight : UIComponent
    {
        private float _strength;
        private Vector2 _at = new Vector2(0.5f);

        protected override void OnUpdate(float dt)
        {
            if (IsHovered) _at = UI.Focused == Element ? new Vector2(0.5f, 0.3f) : LocalPointer;
            _strength = MathHelper.Lerp(_strength, IsHovered ? 1 : 0, UIMotion.Damp(9, dt));
        }

        protected override void OnDraw(UIRenderer r)
        {
            Vector4 color = UIStyles.ParseColorVector(Text("color", "#6d4bff"));
            color.W *= 0.42f * _strength;
            Glows.Draw(r, Element, Glows.Spot, _at * Element.Size, Number("range", 300), 0, color);
        }
    }

    /// <summary>The element is pulled towards a nearby mouse: <c>data-range</c>, <c>data-strength</c>.</summary>
    public sealed class Magnetic : UIComponent
    {
        private Spring2 _pull;

        protected override void OnUpdate(float dt)
        {
            Vector2 away = UI.Pointer.Position - (Element.Position + Element.Size * 0.5f);
            float reach = Number("range", 70);
            bool near = UI.Pointer.Active && MathF.Abs(away.X) < Element.Size.X * 0.5f + reach &&
                        MathF.Abs(away.Y) < Element.Size.Y * 0.5f + reach;
            Vector2 offset = _pull.Step(near ? away * Number("strength", 0.28f) : Vector2.Zero, dt, 200, 15);
            UITransform t = Element.MotionTransform;
            t.X += offset.X;
            t.Y += offset.Y;
            Element.MotionTransform = t;
        }
    }

    /// <summary>A light travels along the border: <c>data-color</c>, <c>data-speed</c> (turns per second).</summary>
    public sealed class GlowBorder : UIComponent
    {
        protected override void OnDrawOver(UIRenderer r)
        {
            Vector4 color = UIStyles.ParseColorVector(Text("color", "#27d3ff"));
            float phase = (UI.Time * Number("speed", 0.25f)) % 1f;
            Glows.Draw(r, Element, Glows.Border, Vector2.Zero, Number("width", 2), phase, color);
        }
    }

    /// <summary>A ring spreads from the click point.</summary>
    public sealed class Ripple : UIComponent
    {
        private float _age = 10;
        private Vector2 _at;

        protected override void OnClick()
        {
            _age = 0;
            _at = UI.Focused == Element ? Element.Size * 0.5f : LocalPointer * Element.Size;
        }

        protected override void OnUpdate(float dt) => _age += dt;

        protected override void OnDrawOver(UIRenderer r)
        {
            if (_age > 0.6f || UIMotion.Reduced) return;
            float t = _age / 0.6f;
            Glows.Draw(r, Element, Glows.Ring, _at, Easing.Out.Apply(t) * Element.Size.Length(), 0,
                       new Vector4(1, 1, 1, 0.45f * (1 - t)));
        }
    }

    /// <summary>Moves slower or faster than the page: <c>data-depth</c> (0.2 = a bit slower).</summary>
    public sealed class Parallax : UIComponent
    {
        protected override void OnUpdate(float dt)
        {
            if (UIMotion.Reduced) return;
            float away = UI.CanvasSize.Y * 0.5f - (Element.Position.Y + Element.Size.Y * 0.5f);
            UITransform t = Element.MotionTransform;
            t.Y += away * Number("depth", 0.2f);
            Element.MotionTransform = t;
        }
    }
}
