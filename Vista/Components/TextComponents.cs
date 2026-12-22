using System;
using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>
    /// Draws the element's text letter by letter, so each can move, fade and change colour, while the DOM keeps one
    /// element. With <c>background-clip: text</c> the letters take the element's gradient.
    /// </summary>
    public abstract class GlyphText : UIComponent
    {
        protected struct Glyph
        {
            public UIGlyph Layout;
            public char Char;
            public Vector2 Offset;
            public float Scale, Rotation, Alpha, Blur;
            public Vector4 Color;
        }

        private static readonly StringBuilder Buffer = new StringBuilder(1);
        /// <summary>Seconds since the element was first on screen.</summary>
        protected float Elapsed { get; private set; }

        /// <summary>Starts the entrance again.</summary>
        public void Restart() => Elapsed = 0;

        protected bool OnScreen =>
            Element.IsVisible && Element.Position.Y < UI.CanvasSize.Y * 0.94f && Element.Position.Y + Element.Size.Y > 0;

        protected override void OnMount() => Element.HideOwnText = true;

        protected override void OnUpdate(float dt)
        {
            if (Elapsed > 0 || OnScreen) Elapsed += UIMotion.Reduced ? 1000 : dt;
        }

        protected abstract void Animate(ref Glyph glyph, int count);

        protected override void OnDraw(UIRenderer r)
        {
            SpriteFont font = Element.Font;
            if (font == null || Elapsed <= 0) return;
            var glyphs = Element.Glyphs;
            if (glyphs.Count == 0) return;
            UIComputedStyle style = Element.Style;
            r.SetWorld(Element);
            bool gradient = style.TextGradient && style.BackgroundGradient != null &&
                            r.BeginTextGradient(Element, style.BackgroundGradient, GradientOffset);
            SpriteBatch batch = gradient ? r.Batch : r.TextBatch();

            foreach (UIGlyph layout in glyphs)
            {
                var g = new Glyph { Layout = layout, Char = layout.Char, Scale = 1, Alpha = 1, Color = gradient ? Vector4.One : Element.TextColor };
                Animate(ref g, glyphs.Count);
                if (g.Alpha <= 0.003f) continue;
                Color color = UIStyles.Premultiply(g.Color, g.Alpha * Element.EffectiveOpacity);
                Buffer.Clear().Append(g.Char);
                var origin = new Vector2(layout.Advance, font.LineSpacing) * 0.5f;
                Vector2 position = layout.Position + origin + g.Offset;
                if (g.Blur > 0.4f)
                {
                    // Cheap blur: faint copies on a ring.
                    Color faint = color * 0.16f;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * MathHelper.TwoPi / 8;
                        var spread = new Vector2(MathF.Cos(a), MathF.Sin(a)) * g.Blur * (i % 2 == 0 ? 1f : 0.55f);
                        batch.DrawString(font, Buffer, position + spread, faint, g.Rotation, origin, g.Scale, SpriteEffects.None, 0);
                    }
                }
                else batch.DrawString(font, Buffer, position, color, g.Rotation, origin, g.Scale, SpriteEffects.None, 0);
            }
            if (gradient) r.EndTextGradient();
        }

        protected virtual float GradientOffset => 0;
    }

    /// <summary>Letters or words enter one after another: <c>effect="rise|fall|scale|wave" by="letter|word"</c>.</summary>
    public sealed class SplitText : GlyphText
    {
        protected override void Animate(ref Glyph g, int count)
        {
            int unit = Text("by") == "word" ? g.Layout.Word : g.Layout.Index;
            float t = (Elapsed * 1000 - Number("delay", 0) - unit * Number("stagger", 28)) / Math.Max(1, Number("duration", 600));
            float p = Easing.Out.Apply(t);
            g.Alpha = MathHelper.Clamp(t * 2, 0, 1);
            switch (Text("effect", "rise"))
            {
                case "fall": g.Offset.Y = -(1 - p) * 46; break;
                case "scale": g.Scale = 0.3f + 0.7f * p; break;
                case "wave":
                    g.Offset.Y = (1 - p) * 46;
                    if (!UIMotion.Reduced && t > 1) g.Offset.Y = MathF.Sin(Elapsed * 2.5f - g.Layout.Index * 0.35f) * 5;
                    break;
                default:
                    g.Offset.Y = (1 - p) * 46;
                    g.Rotation = (1 - p) * 0.18f;
                    break;
            }
        }
    }

    /// <summary>Words sharpen into place.</summary>
    public sealed class BlurText : GlyphText
    {
        protected override void Animate(ref Glyph g, int count)
        {
            float t = (Elapsed * 1000 - Number("delay", 0) - g.Layout.Word * Number("stagger", 70)) / 700f;
            float p = Easing.Out.Apply(t);
            g.Alpha = MathHelper.Clamp(t * 1.5f, 0, 1);
            g.Blur = (1 - p) * Number("blur", 9);
            g.Offset.Y = (1 - p) * 14;
        }
    }

    /// <summary>A band of light sweeps across the text: <c>speed</c> sweeps per second.</summary>
    public sealed class ShinyText : GlyphText
    {
        protected override void Animate(ref Glyph g, int count)
        {
            if (UIMotion.Reduced) return;
            float left = Element.Position.X, width = Math.Max(1, Element.Size.X);
            float at = (g.Layout.Position.X - left + (g.Layout.Position.Y - Element.Position.Y) * 0.3f) / width;
            float band = (UI.Time * Number("speed", 0.45f)) % 1f * 1.6f - 0.3f;
            float light = MathF.Max(0, 1 - MathF.Abs(at - band) / 0.14f);
            g.Color = Vector4.Lerp(g.Color, Vector4.One, light);
        }
    }

    /// <summary>A moving colour gradient over the letters: <c>colors</c> and <c>speed</c>.</summary>
    public sealed class GradientText : GlyphText
    {
        private CssGradient _gradient;
        private string _key;

        protected override float GradientOffset => UI.Time * Number("speed", 0.12f);

        protected override void OnDraw(UIRenderer r)
        {
            if (Element.Style.BackgroundGradient != null) { base.OnDraw(r); return; }
            // Without a CSS gradient, the colors attribute makes one.
            string key = Text("colors", "#6d4bff #27d3ff #ff4fd8");
            if (key != _key)
            {
                _key = key;
                Vector4[] colors = Colors("colors", key);
                _gradient = new CssGradient { Angle = 90 };
                for (int i = 0; i < colors.Length; i++)
                {
                    _gradient.Stops.Add(colors[i]);
                    _gradient.Positions.Add(colors.Length > 1 ? i / (float)(colors.Length - 1) : 0);
                }
            }
            (Element.Style.BackgroundGradient, Element.Style.TextGradient) = (_gradient, true);
            base.OnDraw(r);
        }

        protected override void Animate(ref Glyph g, int count)
        {
            g.Alpha = MathHelper.Clamp(Elapsed * 2, 0, 1);
        }
    }

    /// <summary>Random characters settle into the text: <c>speed</c> letters per second, <c>on="view|hover"</c>.</summary>
    public sealed class DecryptText : GlyphText
    {
        private const string Noise = "ABCDEFGHJKLMNPQRSTUVWXYZ0123456789#%&*+=<>";
        private float _since;
        private bool _wasHovered;

        protected override void OnUpdate(float dt)
        {
            base.OnUpdate(dt);
            if (Elapsed > 0) _since += UIMotion.Reduced ? 1000 : dt;
            if (Text("on") == "hover" && IsHovered && !_wasHovered) _since = 0;
            _wasHovered = IsHovered;
        }

        protected override void Animate(ref Glyph g, int count)
        {
            if (g.Layout.Index < _since * Number("speed", 18)) return;
            int hash = unchecked((g.Layout.Index * 73856093) ^ ((int)(Elapsed * 18) * 19349663));
            g.Char = Noise[(hash & 0x7fffffff) % Noise.Length];
            g.Color *= new Vector4(0.6f, 0.75f, 1f, 1f);
        }
    }

    /// <summary>A number counts to its value: <c>to from decimals prefix suffix duration</c>.</summary>
    public sealed class CountUp : UIComponent
    {
        private float _elapsed;

        public bool Done { get; private set; }
        public void Restart() { _elapsed = 0; Done = false; }

        protected override void OnUpdate(float dt)
        {
            bool visible = Element.IsVisible && Element.Position.Y < UI.CanvasSize.Y * 0.92f && Element.Position.Y + Element.Size.Y > 0;
            if (_elapsed > 0 || visible) _elapsed += UIMotion.Reduced ? 1000 : dt;
            float t = _elapsed / Math.Max(0.01f, Number("duration", 1.6f));
            Done = t >= 1;
            float value = MathHelper.Lerp(Number("from", 0), Number("to", 100), Easing.EaseOut.Apply(t));
            Element.TextOverride = Text("prefix") +
                value.ToString("N" + (int)Number("decimals", 0), CultureInfo.InvariantCulture) + Text("suffix");
        }
    }

    /// <summary>Words swap in place: <c>words="a|b|c" interval="2.2"</c>.</summary>
    public sealed class RotatingText : GlyphText
    {
        private float _timer;
        private int _index;

        protected override void OnUpdate(float dt)
        {
            base.OnUpdate(dt);
            string[] words = Text("words", "one|two|three").Split('|');
            _timer += dt;
            if (_timer >= Number("interval", 2.2f) && !UIMotion.Reduced)
            {
                _timer = 0;
                _index++;
            }
            Element.TextOverride = words[_index % words.Length];
        }

        protected override void Animate(ref Glyph g, int count)
        {
            float t = (_timer - g.Layout.Index * 0.025f) / 0.45f;
            float leaving = (_timer - (Number("interval", 2.2f) - 0.25f) - g.Layout.Index * 0.012f) / 0.2f;
            if (UIMotion.Reduced) return;
            float p = Easing.Out.Apply(t), q = Easing.EaseIn.Apply(leaving);
            g.Offset.Y = (1 - p) * 30 - q * 30;
            g.Alpha = MathHelper.Clamp(t * 2, 0, 1) * (1 - q);
        }
    }
}
