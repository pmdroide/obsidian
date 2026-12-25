using System;
using System.Collections.Generic;
using System.Text;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>One character of an element's text where the layout put it (UI units, top left of its line box).</summary>
    public struct UIGlyph
    {
        public char Char;
        public Vector2 Position;
        public float Advance;
        public int Index, Word, Line;
    }

    /// <summary>
    /// Visual mirror of one DOM element. Layout is absolute: <c>left/top/right/bottom/width/height</c>
    /// (px or % of the parent box) plus margins, relative to the parent's box. Supports backgrounds,
    /// gradients, borders, rounded corners, shadows, transforms, keyframe animations, blur, clipping,
    /// opacity, text (alignment, wrapping, letter spacing, shadow) and transitions.
    /// </summary>
    public class UIElement
    {
        public IElement DomNode { get; private set; }
        public UIElement Parent { get; internal set; }
        public List<UIElement> Children { get; private set; } = new List<UIElement>();
        public UIManager Manager { get; internal set; }

        /// <summary>Layout box in UI units (screen pixels, or reference pixels when the manager scales).</summary>
        public Rectangle ScreenBounds { get; private set; }
        public Vector2 Position => new Vector2(_absX, _absY);
        public Vector2 Size => new Vector2(_w, _h);

        /// <summary>Script-driven multiplier on top of the CSS opacity (pulses, fades). 1 = unchanged.</summary>
        public float RuntimeOpacity { get; set; } = 1f;
        /// <summary>Script-driven offset added after layout, in UI units. Moves the children too.</summary>
        public Vector2 RuntimeOffset { get; set; }
        /// <summary>Replaces the styled width and height while set (an editor's resize drag).</summary>
        public Vector2? RuntimeSize { get; set; }
        /// <summary>Children in the order they are painted: by z-index, then document order.</summary>
        public IReadOnlyList<UIElement> PaintOrder => DrawOrder();
        /// <summary>Script-driven transform on top of the CSS one. Doesn't affect hit testing.</summary>
        public UITransform RuntimeTransform = UITransform.Identity;
        /// <summary>Script-driven blur in UI units, added to the CSS one.</summary>
        public float RuntimeBlur { get; set; }
        /// <summary>Script-driven tint multiplied into the background and text colour (straight alpha).</summary>
        public Vector4 RuntimeColor { get; set; } = Vector4.One;

        // What components write. Reset before they update each frame, so several of them add up.
        public UITransform MotionTransform = UITransform.Identity;
        public float MotionOpacity = 1f, MotionBlur;

        /// <summary>Shifts the children (scroll views). Hit testing follows.</summary>
        public Vector2 ScrollOffset { get; set; }
        /// <summary>Shown instead of the element's own text, without touching the DOM.</summary>
        public string TextOverride { get; set; }
        /// <summary>Set by components that draw the text themselves.</summary>
        public bool HideOwnText { get; set; }

        /// <summary>Opacity after transitions, <see cref="RuntimeOpacity"/> and every ancestor's opacity.</summary>
        public float EffectiveOpacity { get; private set; } = 1f;
        public bool IsVisible => Style != null && !Style.DisplayNone && !Style.Hidden && EffectiveOpacity > 0.003f;

        /// <summary>Blur after animation and components, in UI units.</summary>
        public float EffectiveBlur { get; private set; }
        /// <summary>This element's and every ancestor's transform, for drawing.</summary>
        public Matrix World { get; private set; } = Matrix.Identity;
        public bool IsTransformed { get; private set; }
        private Matrix _hitWorld = Matrix.Identity;
        private bool _hitTransformed;

        /// <summary>The text colour as it is this frame (straight alpha).</summary>
        public Vector4 TextColor => _color * RuntimeColor;
        public Vector4 BackgroundColor => _background * RuntimeColor;

        public UIComputedStyle Style { get; private set; }
        internal bool StyleDirty = true;
        internal List<UIComponent> Components;

        // Animated values. Unsettled elements snap to their targets on the next layout.
        private bool _settled;
        private float _x, _y, _w, _h, _opacity, _blur;
        private Vector4 _background, _color;
        private readonly Vector4[] _border = new Vector4[4];
        private UITransform _transform = UITransform.Identity;
        private float _absX, _absY;

        private struct Tween { public Vector4 From, To; public float Elapsed; public bool Set; }
        private Tween[] _tweens;
        private UITransform _transformFrom, _transformTo = UITransform.Identity;
        private float _transformElapsed;

        private List<AnimationPlayer> _players;
        private List<UIElement> _drawOrder;

        // Glyph cache.
        private string _glyphText;
        private float _glyphWidth, _glyphHeight;
        private UIComputedStyle _glyphStyle;
        private readonly List<UIGlyph> _glyphs = new List<UIGlyph>();
        private readonly List<string> _lines = new List<string>();
        private readonly List<Vector2> _linePositions = new List<Vector2>();

        private static readonly StringBuilder CharBuffer = new StringBuilder(1);

        public UIElement(IElement domNode, UIElement parent = null)
        {
            DomNode = domNode;
            Parent = parent;
        }

        /// <summary>The element's component of that type (its tag or a <c>data-use</c> behaviour), or null.</summary>
        public T Component<T>() where T : UIComponent
        {
            if (Components != null)
                foreach (UIComponent component in Components)
                    if (component is T found) return found;
            return null;
        }

        /// <summary>A custom property of this element or an ancestor.</summary>
        public string Variable(string name)
        {
            for (UIElement e = this; e != null; e = e.Parent)
                if (e.Style?.Variables != null && e.Style.Variables.TryGetValue(name, out string value))
                    return UIComputedStyle.Resolve(value, e.Variable);
            return Manager?.RootVariable(name);
        }

        internal void ComputeStyle()
        {
            try
            {
                var cascaded = DomNode.Owner?.DefaultView?.GetStyleCollection().ComputeCascadedStyle(DomNode);
                Style = UIComputedStyle.From(DomNode.ComputeCurrentStyle(), cascaded, name => Parent?.Variable(name) ?? Manager?.RootVariable(name));
            }
            catch (Exception ex)
            {
                // A value AngleSharp can't compute must not take the game down: hide this element
                // (and its subtree) until it is restyled.
                System.Diagnostics.Debug.WriteLine($"[Vista UI] style of <{DomNode.LocalName} id='{DomNode.Id}'> failed: {ex.Message}");
                Style = new UIComputedStyle { Hidden = true };
            }
            StyleDirty = false;
            if (Style.DisplayNone) Unsettle();
        }

        private void Unsettle()
        {
            _settled = false;
            _players = null; // animations restart when the element comes back
        }

        internal void MarkSubtreeDirty()
        {
            StyleDirty = true;
            foreach (var child in Children) child.MarkSubtreeDirty();
        }

        /// <summary>Lays out this element inside <paramref name="parentBounds"/> (no animation).</summary>
        public void CalculateLayout(Rectangle parentBounds) =>
            CalculateLayout(new Vector4(parentBounds.X, parentBounds.Y, parentBounds.Width, parentBounds.Height), 1f, 0f);

        internal void CalculateLayout(Vector4 parent, float parentOpacity, float dt)
        {
            if (Style == null || StyleDirty) ComputeStyle();
            UIComputedStyle s = Style;
            if (s.DisplayNone)
            {
                EffectiveOpacity = 0f;
                return;
            }

            float pw = parent.Z, ph = parent.W;
            float ml = s.MarginLeft.Resolve(pw, 0), mr = s.MarginRight.Resolve(pw, 0);
            float mt = s.MarginTop.Resolve(pw, 0), mb = s.MarginBottom.Resolve(pw, 0);
            float w = !s.Width.IsAuto ? s.Width.Resolve(pw, pw)
                    : !s.Left.IsAuto && !s.Right.IsAuto ? pw - s.Left.Resolve(pw, 0) - s.Right.Resolve(pw, 0) - ml - mr
                    : pw;
            float h = !s.Height.IsAuto ? s.Height.Resolve(ph, ph)
                    : !s.Top.IsAuto && !s.Bottom.IsAuto ? ph - s.Top.Resolve(ph, 0) - s.Bottom.Resolve(ph, 0) - mt - mb
                    : ph;

            if (RuntimeSize is Vector2 forced) { w = forced.X; h = forced.Y; }

            float x = !s.Left.IsAuto ? s.Left.Resolve(pw, 0) + ml
                    : !s.Right.IsAuto ? pw - w - s.Right.Resolve(pw, 0) - mr
                    : ml;
            float y = !s.Top.IsAuto ? s.Top.Resolve(ph, 0) + mt
                    : !s.Bottom.IsAuto ? ph - h - s.Bottom.Resolve(ph, 0) - mb
                    : mt;

            if (!_settled)
            {
                _x = x; _y = y; _w = w; _h = h;
                _opacity = s.Opacity;
                _background = s.Background;
                _color = s.Color;
                _blur = s.Blur;
                _transform = _transformFrom = _transformTo = s.Transform;
                _tweens = null;
                Array.Copy(s.BorderColor, _border, 4);
                _settled = true;
            }
            else
            {
                float horizontal = Math.Max(s.TransitionFor("left"), s.TransitionFor("right"));
                float vertical = Math.Max(s.TransitionFor("top"), s.TransitionFor("bottom"));
                _x = Approach(0, _x, x, horizontal, dt);
                _y = Approach(1, _y, y, vertical, dt);
                _w = Approach(2, _w, w, s.TransitionFor("width"), dt);
                _h = Approach(3, _h, h, s.TransitionFor("height"), dt);
                _opacity = Approach(4, _opacity, s.Opacity, s.TransitionFor("opacity"), dt);
                _background = Approach(5, _background, s.Background, s.TransitionFor("background-color"), dt);
                _color = Approach(6, _color, s.Color, s.TransitionFor("color"), dt);
                _border[0] = Approach(7, _border[0], s.BorderColor[0], s.TransitionFor("border-top-color"), dt);
                _border[1] = Approach(8, _border[1], s.BorderColor[1], s.TransitionFor("border-right-color"), dt);
                _border[2] = Approach(9, _border[2], s.BorderColor[2], s.TransitionFor("border-bottom-color"), dt);
                _border[3] = Approach(10, _border[3], s.BorderColor[3], s.TransitionFor("border-left-color"), dt);
                _blur = Approach(11, _blur, s.Blur, s.TransitionFor("filter"), dt);
                ApproachTransform(s, s.TransitionFor("transform"), dt);
            }

            // Keyframes win over transitions.
            float opacity = _opacity, blur = _blur;
            UITransform transform = _transform;
            Animate(dt, ref opacity, ref blur, ref transform);

            _absX = parent.X + _x + RuntimeOffset.X;
            _absY = parent.Y + _y + RuntimeOffset.Y;
            EffectiveOpacity = parentOpacity * opacity * MathHelper.Clamp(RuntimeOpacity, 0f, 1f) * MathHelper.Clamp(MotionOpacity, 0f, 1f);
            if (s.Hidden) EffectiveOpacity = 0f;
            EffectiveBlur = blur + RuntimeBlur + MotionBlur;

            ScreenBounds = new Rectangle((int)MathF.Round(_absX), (int)MathF.Round(_absY), (int)MathF.Round(_w), (int)MathF.Round(_h));

            var size = new Vector2(_w, _h);
            var origin = new Vector2(_absX + s.OriginX.Resolve(_w, _w * 0.5f), _absY + s.OriginY.Resolve(_h, _h * 0.5f));
            UITransform drawn = UITransform.Combine(UITransform.Combine(transform, RuntimeTransform), MotionTransform);
            bool parentMoved = Parent?.IsTransformed == true;
            IsTransformed = parentMoved || !drawn.IsIdentity;
            World = !drawn.IsIdentity ? (parentMoved ? drawn.ToMatrix(origin, size) * Parent.World : drawn.ToMatrix(origin, size))
                  : parentMoved ? Parent.World : Matrix.Identity;
            bool parentHit = Parent?._hitTransformed == true;
            _hitTransformed = parentHit || !transform.IsIdentity;
            _hitWorld = !transform.IsIdentity ? (parentHit ? transform.ToMatrix(origin, size) * Parent._hitWorld : transform.ToMatrix(origin, size))
                      : parentHit ? Parent._hitWorld : Matrix.Identity;

            var self = new Vector4(_absX - ScrollOffset.X, _absY - ScrollOffset.Y, _w, _h);
            foreach (var child in Children)
                child.CalculateLayout(self, EffectiveOpacity, dt);
        }

        private void Animate(float dt, ref float opacity, ref float blur, ref UITransform transform)
        {
            List<AnimationSpec> specs = Style.Animations;
            if (specs == null || Manager == null) { _players = null; return; }
            _players ??= new List<AnimationPlayer>();
            for (int i = 0; i < specs.Count; i++)
            {
                if (i == _players.Count) _players.Add(new AnimationPlayer());
                AnimationPlayer player = _players[i];
                if (player.Name != specs[i].Name) { player.Name = specs[i].Name; player.Time = 0; }
                else player.Time += dt;
                if (Manager.PreviewTime is float shown) player.Time = shown;
                Keyframes frames = Manager.FindKeyframes(player.Name);
                frames?.Apply(specs[i], player.Time, ref opacity, ref blur, ref transform, ref _background, ref _color,
                              Manager.PreviewTime.HasValue);
            }
        }

        private void ApproachTransform(UIComputedStyle s, float duration, float dt)
        {
            if (duration <= 0f || UIMotion.Reduced) { _transform = _transformTo = s.Transform; return; }
            if (!_transformTo.Equals(s.Transform))
            {
                _transformFrom = _transform;
                _transformTo = s.Transform;
                _transformElapsed = 0;
            }
            _transformElapsed += dt;
            if (s.TransitionEasing is Easing easing)
                _transform = UITransform.Lerp(_transformFrom, _transformTo,
                    easing.Apply((_transformElapsed - s.TransitionDelay) / duration));
            else
                _transform = UITransform.Lerp(_transform, _transformTo, 1f - MathF.Exp(-dt * 5f / duration));
        }

        /// <summary>
        /// Moves towards the target: with the CSS timing function or delay when the element has one, otherwise
        /// Vista's exponential ease (covers ~99% of the gap in <paramref name="duration"/> seconds).
        /// </summary>
        private Vector4 Approach(int slot, Vector4 current, Vector4 target, float duration, float dt)
        {
            if (duration <= 0f || UIMotion.Reduced) return target;
            UIComputedStyle s = Style;
            if (s.TransitionEasing == null && s.TransitionDelay <= 0f)
            {
                if (dt <= 0f) return current;
                Vector4 v = Vector4.Lerp(current, target, 1f - MathF.Exp(-dt * 5f / duration));
                return Vector4.DistanceSquared(v, target) < 1e-6f ? target : v;
            }
            _tweens ??= new Tween[12];
            ref Tween tween = ref _tweens[slot];
            if (!tween.Set || tween.To != target)
            {
                tween = new Tween { From = current, To = target, Set = true };
                if (current == target) tween.Elapsed = duration + s.TransitionDelay;
            }
            tween.Elapsed += dt;
            float t = MathHelper.Clamp((tween.Elapsed - s.TransitionDelay) / duration, 0f, 1f);
            return t >= 1f ? target : Vector4.Lerp(tween.From, target, (s.TransitionEasing ?? Easing.Ease).Apply(t));
        }

        private float Approach(int slot, float current, float target, float duration, float dt) =>
            Approach(slot, new Vector4(current, 0, 0, 0), new Vector4(target, 0, 0, 0), duration, dt).X;

        ////////////////////////////////////////////////////////////////////////////////
        //  DRAW
        ////////////////////////////////////////////////////////////////////////////////

        internal void Draw(UIRenderer r)
        {
            if (!IsVisible) return;
            if (r.DrawBlurred(this)) return;
            DrawContents(r);
        }

        internal void DrawContents(UIRenderer r)
        {
            UIComputedStyle s = Style;
            float alpha = EffectiveOpacity;
            UIBlend outerBlend = r.Blend;
            if (s.Blend != UIBlend.Normal) r.Blend = s.Blend;

            // Elements far outside the canvas aren't drawn (a page scrolls through several screens).
            bool offScreen = !IsTransformed && !r.Intersects(_absX - 150, _absY - 150, _w + 300, _h + 300);
            if (!offScreen)
            {
                r.SetWorld(this);
                DrawBox(r, s, alpha);
                if (Components != null)
                    foreach (UIComponent component in Components) component.Draw(r);
                r.SetWorld(this);
                DrawBorders(r, s, alpha);
                if (!HideOwnText) DrawTextContent(r, s, alpha);
            }

            if (s.ClipChildren) r.PushClip(this);
            foreach (var child in DrawOrder()) child.Draw(r);
            if (s.ClipChildren) r.PopClip();

            if (!offScreen && Components != null)
            {
                r.SetWorld(this);
                foreach (UIComponent component in Components) component.DrawOver(r);
            }
            r.Blend = outerBlend;
        }

        /// <summary>Children in paint order: by z-index, then document order.</summary>
        private List<UIElement> DrawOrder()
        {
            bool ordered = false;
            foreach (var child in Children) ordered |= child.Style?.ZIndex != 0;
            if (!ordered) return Children;
            _drawOrder ??= new List<UIElement>();
            _drawOrder.Clear();
            foreach (var child in Children)
            {
                int at = _drawOrder.Count;
                while (at > 0 && (_drawOrder[at - 1].Style?.ZIndex ?? 0) > (child.Style?.ZIndex ?? 0)) at--;
                _drawOrder.Insert(at, child);
            }
            return _drawOrder;
        }

        /// <summary>The corner radii in UI units: top left, top right, bottom right, bottom left.</summary>
        public Vector4 Radii
        {
            get
            {
                float limit = Math.Min(_w, _h) * 0.5f;
                float R(int i) => Math.Min(limit, Style.Radius[i].Resolve(_w, 0));
                return Style?.HasRadius == true ? new Vector4(R(0), R(1), R(2), R(3)) : Vector4.Zero;
            }
        }

        private void DrawBox(UIRenderer r, UIComputedStyle s, float alpha)
        {
            var rect = new Vector4(_absX, _absY, _w, _h);
            Vector4 radii = Radii;
            if (s.BoxShadows != null)
                foreach (BoxShadow shadow in s.BoxShadows)
                    if (!shadow.Inset) r.Shadow(rect, radii, shadow, alpha);
            if (s.BackdropBlur > 0) r.Backdrop(this, rect, radii, alpha);
            if (BackgroundColor.W > 0f) r.Fill(rect, radii, BackgroundColor, alpha);
            if (s.BackgroundGradient != null && !s.TextGradient) r.Gradient(rect, radii, s.BackgroundGradient, s.BackgroundGradientKey, alpha);
            if (s.BoxShadows != null)
                foreach (BoxShadow shadow in s.BoxShadows)
                    if (shadow.Inset) r.Shadow(rect, radii, shadow, alpha);
        }

        private void DrawBorders(UIRenderer r, UIComputedStyle s, float alpha)
        {
            float top = s.BorderWidth[0], right = s.BorderWidth[1], bottom = s.BorderWidth[2], left = s.BorderWidth[3];
            if (s.HasRadius && top > 0)
            {
                // A rounded border is one width and colour all round (the top one).
                r.Border(new Vector4(_absX, _absY, _w, _h), Radii, top, _border[0], alpha);
                return;
            }
            if (top > 0) r.Rect(_absX, _absY, _w, top, _border[0], alpha);
            if (bottom > 0) r.Rect(_absX, _absY + _h - bottom, _w, bottom, _border[2], alpha);
            if (left > 0) r.Rect(_absX, _absY + top, left, _h - top - bottom, _border[3], alpha);
            if (right > 0) r.Rect(_absX + _w - right, _absY + top, right, _h - top - bottom, _border[1], alpha);
        }

        private void DrawTextContent(UIRenderer r, UIComputedStyle s, float alpha)
        {
            SpriteFont font = Font;
            if (font == null) return;
            LayoutText();
            if (_lines.Count == 0) return;

            Color color = UIStyles.Premultiply(TextColor, alpha);
            Color shadow = UIStyles.Premultiply(s.ShadowColor, alpha);
            bool gradient = s.TextGradient && s.BackgroundGradient != null &&
                            r.BeginTextGradient(this, s.BackgroundGradient, 0f);
            if (gradient) color = Color.White * alpha;
            SpriteBatch batch = gradient ? r.Batch : r.TextBatch();

            for (int i = 0; i < _lines.Count; i++)
            {
                string line = _lines[i];
                // Whole pixels keep glyphs crisp; moving text is left alone so slow motion doesn't jitter.
                Vector2 pen = IsTransformed ? _linePositions[i] : Vector2.Round(_linePositions[i]);
                if (s.HasShadow && !gradient)
                {
                    if (s.ShadowBlur > 0.5f)
                    {
                        // Cheap soft shadow: the offset copy plus four faint copies around it.
                        float radius = s.ShadowBlur * 0.5f;
                        Color soft = shadow * 0.35f;
                        DrawLine(batch, font, line, pen + s.ShadowOffset + new Vector2(radius, 0), soft, s.LetterSpacing);
                        DrawLine(batch, font, line, pen + s.ShadowOffset + new Vector2(-radius, 0), soft, s.LetterSpacing);
                        DrawLine(batch, font, line, pen + s.ShadowOffset + new Vector2(0, radius), soft, s.LetterSpacing);
                        DrawLine(batch, font, line, pen + s.ShadowOffset + new Vector2(0, -radius), soft, s.LetterSpacing);
                    }
                    DrawLine(batch, font, line, pen + s.ShadowOffset, shadow * 0.6f, s.LetterSpacing);
                }
                DrawLine(batch, font, line, pen, color, s.LetterSpacing);
            }
            if (gradient) r.EndTextGradient();
        }

        private void DrawLine(SpriteBatch spriteBatch, SpriteFont font, string line, Vector2 pen, Color color, float spacing)
        {
            if (spacing == 0f)
            {
                spriteBatch.DrawString(font, line, pen, color);
                return;
            }
            foreach (char ch in line)
            {
                if (ch != ' ')
                {
                    CharBuffer.Clear().Append(ch);
                    spriteBatch.DrawString(font, CharBuffer, pen, color);
                }
                pen.X += Manager.Fonts.Advance(font, ch) + spacing;
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  TEXT LAYOUT
        ////////////////////////////////////////////////////////////////////////////////

        public SpriteFont Font => Style == null ? null : Manager?.Fonts.Resolve(Style.FontFamily);

        /// <summary>The characters of the element's text where they belong (spaces left out).</summary>
        public IReadOnlyList<UIGlyph> Glyphs
        {
            get
            {
                LayoutText();
                return _glyphs;
            }
        }

        /// <summary>The element's own text as CSS shows it (whitespace collapsed, case applied).</summary>
        public string DisplayText
        {
            get
            {
                if (Style == null) return "";
                string text = TextOverride ?? GetOwnText(Style.PreserveNewlines);
                return Style.Uppercase ? text.ToUpperInvariant() : Style.Lowercase ? text.ToLowerInvariant() : text;
            }
        }

        private void LayoutText()
        {
            UIComputedStyle s = Style;
            SpriteFont font = Font;
            string text = DisplayText;
            if (font == null || string.IsNullOrWhiteSpace(text))
            {
                _glyphs.Clear();
                _lines.Clear();
                _glyphText = null;
                return;
            }
            if (text == _glyphText && _glyphWidth == _w && _glyphHeight == _h && _glyphStyle == s && _linePositions.Count > 0 &&
                _origin == new Vector2(_absX, _absY)) return;

            bool sameLines = text == _glyphText && _glyphWidth == _w && _glyphStyle == s;
            _glyphText = text; _glyphWidth = _w; _glyphHeight = _h; _glyphStyle = s;
            _origin = new Vector2(_absX, _absY);
            UIFontRegistry fonts = Manager.Fonts;
            string drawable = fonts.MakeDrawable(font, text);

            float left = _absX + s.BorderWidth[3] + s.PaddingLeft;
            float top = _absY + s.BorderWidth[0] + s.PaddingTop;
            float contentW = _w - s.BorderWidth[1] - s.BorderWidth[3] - s.PaddingLeft - s.PaddingRight;
            float contentH = _h - s.BorderWidth[0] - s.BorderWidth[2] - s.PaddingTop - s.PaddingBottom;

            if (!sameLines) Wrap(fonts, font, drawable, s.NoWrap ? float.MaxValue : contentW, s.LetterSpacing);
            float lineHeight = s.LineHeight > 0 ? s.LineHeight : font.LineSpacing * s.LineHeightFactor;
            float glyphOffset = (lineHeight - font.LineSpacing) * 0.5f;
            float blockH = _lines.Count * lineHeight;
            float y = s.VerticalAlign switch
            {
                // Centre the capitals, not the line box (which includes descenders and leading).
                VerticalAlign.Middle => top + (contentH - blockH) * 0.5f + font.LineSpacing * 0.5f - fonts.CapMiddle(font),
                VerticalAlign.Bottom => top + contentH - blockH,
                _ => top,
            };

            _glyphs.Clear();
            _linePositions.Clear();
            int index = 0, word = 0;
            for (int l = 0; l < _lines.Count; l++)
            {
                string line = _lines[l];
                float lineW = Measure(fonts, font, line, s.LetterSpacing);
                float x = s.TextAlign switch
                {
                    TextAlign.Center => left + (contentW - lineW) * 0.5f,
                    TextAlign.Right => left + contentW - lineW,
                    _ => left,
                };
                var pen = new Vector2(x, y + glyphOffset);
                _linePositions.Add(pen);
                foreach (char ch in line)
                {
                    float advance = fonts.Advance(font, ch);
                    if (ch == ' ') word++;
                    else _glyphs.Add(new UIGlyph { Char = ch, Position = pen, Advance = advance, Index = index++, Word = word, Line = l });
                    pen.X += advance + s.LetterSpacing;
                }
                word++;
                y += lineHeight;
            }
        }

        private Vector2 _origin;

        private static float Measure(UIFontRegistry fonts, SpriteFont font, string line, float spacing)
        {
            if (line.Length == 0) return 0f;
            if (spacing == 0f) return font.MeasureString(line).X;
            float w = 0f;
            foreach (char ch in line) w += fonts.Advance(font, ch);
            return w + spacing * (line.Length - 1);
        }

        private void Wrap(UIFontRegistry fonts, SpriteFont font, string text, float width, float spacing)
        {
            _lines.Clear();
            foreach (string paragraph in text.Split('\n'))
            {
                string[] words = paragraph.Split(' ');
                var current = new StringBuilder();
                foreach (string word in words)
                {
                    if (word.Length == 0) continue;
                    string candidate = current.Length == 0 ? word : current + " " + word;
                    if (current.Length > 0 && Measure(fonts, font, candidate, spacing) > width)
                    {
                        _lines.Add(current.ToString());
                        current.Clear().Append(word);
                    }
                    else
                    {
                        current.Clear().Append(candidate);
                    }
                }
                _lines.Add(current.ToString());
            }
        }

        private string _ownRaw, _ownText;

        private string GetOwnText(bool preserveNewlines)
        {
            // AngleSharp's TextContent walks descendants; we only want immediate text nodes here.
            string raw = "";
            foreach (var node in DomNode.ChildNodes)
                if (node.NodeType == NodeType.Text) raw += node.TextContent;
            if (raw == _ownRaw) return _ownText;
            _ownRaw = raw;
            // CSS white-space: collapse runs of whitespace (keeping newlines for pre-line).
            var collapsed = new StringBuilder(raw.Length);
            bool space = false;
            foreach (char ch in raw)
            {
                if (ch == '\n' && preserveNewlines)
                {
                    while (collapsed.Length > 0 && collapsed[collapsed.Length - 1] == ' ') collapsed.Length--;
                    collapsed.Append('\n');
                    space = true;
                }
                else if (char.IsWhiteSpace(ch)) space = collapsed.Length > 0 && collapsed[collapsed.Length - 1] != '\n';
                else
                {
                    if (space) collapsed.Append(' ');
                    space = false;
                    collapsed.Append(ch);
                }
            }
            return _ownText = collapsed.ToString().Trim('\n');
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  HIT TESTING
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>A canvas point in this element's untransformed space (CSS transforms only).</summary>
        public Vector2 ToLocal(Vector2 point)
        {
            if (!_hitTransformed) return point;
            Matrix m = _hitWorld;
            m.M33 = 1; // the zeroed depth row would make it singular
            Vector4 v = Vector4.Transform(new Vector4(point, 0, 1), Matrix.Invert(m));
            return new Vector2(v.X, v.Y) / (v.W == 0 ? 1 : v.W);
        }

        public bool Contains(Vector2 point)
        {
            Vector2 p = ToLocal(point);
            return p.X >= _absX && p.Y >= _absY && p.X < _absX + _w && p.Y < _absY + _h;
        }

        internal void Pick(Vector2 point, List<UIElement> found)
        {
            if (Style == null || Style.DisplayNone) return;
            bool inside = Contains(point);
            if (inside || !Style.ClipChildren)
            {
                List<UIElement> order = DrawOrder();
                for (int i = order.Count - 1; i >= 0; i--) order[i].Pick(point, found);
            }
            if (inside) found.Add(this);
        }

        /// <summary>The corners of the box as drawn (transforms included), clockwise from the top left, in canvas units.</summary>
        public Vector2[] Corners()
        {
            Vector2 Drawn(float x, float y)
            {
                if (!IsTransformed) return new Vector2(x, y);
                Vector4 v = Vector4.Transform(new Vector4(x, y, 0, 1), World);
                return new Vector2(v.X, v.Y) / (v.W == 0 ? 1 : v.W);
            }
            return new[] { Drawn(_absX, _absY), Drawn(_absX + _w, _absY), Drawn(_absX + _w, _absY + _h), Drawn(_absX, _absY + _h) };
        }

        /// <summary>Deepest visible element under <paramref name="point"/> (UI units) that accepts pointer events.</summary>
        public UIElement HitTest(Vector2 point)
        {
            if (Style == null || Style.DisplayNone || Style.Hidden || EffectiveOpacity < 0.05f) return null;
            bool inside = Contains(point);
            if (inside || !Style.ClipChildren)
            {
                List<UIElement> order = DrawOrder();
                for (int i = order.Count - 1; i >= 0; i--)
                {
                    UIElement hit = order[i].HitTest(point);
                    if (hit != null) return hit;
                }
            }
            return inside && Style.PointerEvents ? this : null;
        }
    }
}
