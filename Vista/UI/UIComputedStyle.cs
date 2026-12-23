using System.Collections.Generic;
using AngleSharp.Css.Dom;
using Microsoft.Xna.Framework;

namespace Vista
{
    public enum TextAlign { Left, Center, Right }
    public enum VerticalAlign { Top, Middle, Bottom }
    public enum UIBlend { Normal, Screen, Add }

    /// <summary>One entry of the <c>animation</c> property.</summary>
    public struct AnimationSpec
    {
        public string Name;
        public float Duration, Delay;
        /// <summary>float.PositiveInfinity for <c>infinite</c>.</summary>
        public float Iterations;
        public bool Alternate, Reverse, FillForwards, FillBackwards;
        public Easing Easing;
    }

    /// <summary>
    /// The CSS an element uses, parsed once from AngleSharp's computed style. Computing a style
    /// costs ~0.15 ms, so <see cref="UIManager"/> only recomputes elements whose class, attributes
    /// or position in the tree changed.
    /// </summary>
    public sealed class UIComputedStyle
    {
        public bool DisplayNone;
        public bool Hidden;
        public bool PointerEvents = true;

        public CssLength Left, Top, Right, Bottom, Width, Height;
        /// <summary>Percent margins resolve against the parent's width, as in CSS.</summary>
        public CssLength MarginLeft, MarginTop, MarginRight, MarginBottom;
        public float PaddingLeft, PaddingTop, PaddingRight, PaddingBottom;

        /// <summary>Top, right, bottom, left.</summary>
        public readonly float[] BorderWidth = new float[4];
        public readonly Vector4[] BorderColor = new Vector4[4];

        public Vector4 Background;
        public CssGradient BackgroundGradient;
        public string BackgroundGradientKey;
        public Vector4 Color = Vector4.One;
        public float Opacity = 1f;

        public string FontFamily;
        public TextAlign TextAlign;
        public VerticalAlign VerticalAlign;
        public float LetterSpacing;
        /// <summary>Line box height in pixels; 0 = the font's own line spacing.</summary>
        public float LineHeight;
        public float LineHeightFactor = 1f;
        public bool Uppercase, Lowercase;
        public bool NoWrap;
        public bool PreserveNewlines;

        public bool HasShadow;
        public Vector2 ShadowOffset;
        public float ShadowBlur;
        public Vector4 ShadowColor;

        /// <summary>Corner radii: top left, top right, bottom right, bottom left (px or % of the width).</summary>
        public readonly CssLength[] Radius = new CssLength[4];
        public bool HasRadius;
        public List<BoxShadow> BoxShadows;
        public UITransform Transform = UITransform.Identity;
        public CssLength OriginX = new CssLength(50, LengthUnit.Percent), OriginY = new CssLength(50, LengthUnit.Percent);
        public List<AnimationSpec> Animations;
        public Easing? TransitionEasing;
        public float TransitionDelay;
        public float Blur, BackdropBlur;
        public UIBlend Blend;
        /// <summary><c>background-clip: text</c>: the background gradient paints the letters.</summary>
        public bool TextGradient;
        public bool ClipChildren;
        public int ZIndex;
        /// <summary>This element's own custom properties (<c>--accent</c>), unresolved.</summary>
        public Dictionary<string, string> Variables;

        private Dictionary<string, float> _transitions;
        private float _transitionAll;

        /// <summary>Transition length in seconds for a property ("opacity", "left", ...); 0 = snap.</summary>
        public float TransitionFor(string property)
        {
            if (_transitions != null && _transitions.TryGetValue(property, out float d)) return d;
            return _transitionAll;
        }

        /// <param name="s">AngleSharp's computed style (inheritance applied; colours as rgba()).</param>
        /// <param name="box">
        /// The cascaded (declared) style. Box geometry comes from here: AngleSharp resolves
        /// percentages in the computed style against its render device, not the parent box.
        /// </param>
        /// <param name="lookup">A custom property of an ancestor (or this element), for <c>var()</c>.</param>
        public static UIComputedStyle From(ICssStyleDeclaration s, ICssStyleDeclaration box = null,
                                           System.Func<string, string> lookup = null)
        {
            box ??= s;
            var style = new UIComputedStyle
            {
                DisplayNone = s.GetPropertyValue("display") == "none",
                Hidden = s.GetPropertyValue("visibility") is "hidden" or "collapse",
                PointerEvents = s.GetPropertyValue("pointer-events") != "none",

                Left = UIStyles.ParseLength(box.GetPropertyValue("left")),
                Top = UIStyles.ParseLength(box.GetPropertyValue("top")),
                Right = UIStyles.ParseLength(box.GetPropertyValue("right")),
                Bottom = UIStyles.ParseLength(box.GetPropertyValue("bottom")),
                Width = UIStyles.ParseLength(box.GetPropertyValue("width")),
                Height = UIStyles.ParseLength(box.GetPropertyValue("height")),

                MarginLeft = UIStyles.ParseLength(box.GetPropertyValue("margin-left")),
                MarginTop = UIStyles.ParseLength(box.GetPropertyValue("margin-top")),
                MarginRight = UIStyles.ParseLength(box.GetPropertyValue("margin-right")),
                MarginBottom = UIStyles.ParseLength(box.GetPropertyValue("margin-bottom")),
                PaddingLeft = UIStyles.ParsePixels(box.GetPropertyValue("padding-left")),
                PaddingTop = UIStyles.ParsePixels(box.GetPropertyValue("padding-top")),
                PaddingRight = UIStyles.ParsePixels(box.GetPropertyValue("padding-right")),
                PaddingBottom = UIStyles.ParsePixels(box.GetPropertyValue("padding-bottom")),

                Background = UIStyles.ParseColorVector(s.GetPropertyValue("background-color")),
                FontFamily = s.GetPropertyValue("font-family"),
                LetterSpacing = UIStyles.ParsePixels(s.GetPropertyValue("letter-spacing")),
            };

            string color = s.GetPropertyValue("color");
            if (!string.IsNullOrEmpty(color)) style.Color = UIStyles.ParseColorVector(color);

            string opacity = s.GetPropertyValue("opacity");
            if (!string.IsNullOrEmpty(opacity) && float.TryParse(opacity, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float o))
                style.Opacity = MathHelper.Clamp(o, 0f, 1f);

            Dictionary<string, string> variables = null;
            foreach (ICssProperty property in box)
                if (property.Name.StartsWith("--") && !property.Name.StartsWith("--v-"))
                    (variables ??= new Dictionary<string, string>())[property.Name] = property.Value;
            style.Variables = variables;
            string Find(string name) => variables != null && variables.TryGetValue(name, out string own) ? own : lookup?.Invoke(name);
            string Value(string name) => Resolve(box.GetPropertyValue(name), Find);

            foreach (var (name, target) in new[] { ("color", 0), ("background-color", 1) })
            {
                string declared = box.GetPropertyValue(name);
                if (declared == null || !declared.Contains("var(")) continue;
                Vector4 resolved = UIStyles.ParseColorVector(Resolve(declared, Find));
                if (target == 0) style.Color = resolved; else style.Background = resolved;
            }

            // The declared value keeps stop positions; the computed one turns them into window pixels.
            string image = Value("background-image");
            if (string.IsNullOrEmpty(image) || !image.Contains("gradient(")) image = s.GetPropertyValue("background-image");
            style.BackgroundGradient = UIStyles.ParseGradient(image);
            if (style.BackgroundGradient != null) style.BackgroundGradientKey = image;

            string[] sides = { "top", "right", "bottom", "left" };
            for (int i = 0; i < 4; i++)
            {
                string borderStyle = s.GetPropertyValue("border-" + sides[i] + "-style");
                if (string.IsNullOrEmpty(borderStyle) || borderStyle == "none" || borderStyle == "hidden") continue;
                style.BorderWidth[i] = UIStyles.ParsePixels(s.GetPropertyValue("border-" + sides[i] + "-width"), 3f);
                string borderColor = s.GetPropertyValue("border-" + sides[i] + "-color");
                style.BorderColor[i] = string.IsNullOrEmpty(borderColor) ? style.Color : UIStyles.ParseColorVector(borderColor);
            }

            style.TextAlign = s.GetPropertyValue("text-align") switch
            {
                "center" => TextAlign.Center,
                "right" or "end" => TextAlign.Right,
                _ => TextAlign.Left,
            };
            style.VerticalAlign = s.GetPropertyValue("vertical-align") switch
            {
                "middle" => VerticalAlign.Middle,
                "bottom" or "text-bottom" => VerticalAlign.Bottom,
                _ => VerticalAlign.Top,
            };

            string lineHeight = s.GetPropertyValue("line-height");
            CssLength lh = UIStyles.ParseLength(lineHeight);
            if (lh.Unit == LengthUnit.Pixels && lineHeight.EndsWith("px")) style.LineHeight = lh.Value;
            else if (lh.Unit == LengthUnit.Pixels) style.LineHeightFactor = lh.Value; // unitless multiplier
            else if (lh.Unit == LengthUnit.Percent) style.LineHeightFactor = lh.Value / 100f;

            string transform = s.GetPropertyValue("text-transform");
            style.Uppercase = transform == "uppercase";
            style.Lowercase = transform == "lowercase";

            string whiteSpace = s.GetPropertyValue("white-space");
            style.NoWrap = whiteSpace is "nowrap" or "pre";
            style.PreserveNewlines = whiteSpace is "pre" or "pre-line" or "pre-wrap";

            style.HasShadow = UIStyles.TryParseShadow(s.GetPropertyValue("text-shadow"),
                out style.ShadowOffset, out style.ShadowBlur, out style.ShadowColor);

            ParseTransitions(style, s.GetPropertyValue("transition-property"), s.GetPropertyValue("transition-duration"));
            string timing = Value("transition-timing-function");
            if (!string.IsNullOrEmpty(timing) && Easing.TryParse(UIStyles.SplitTopLevel(timing, ',')[0], out Easing easing))
                style.TransitionEasing = easing;
            List<float> delays = UIStyles.ParseTimes(Value("transition-delay"));
            if (delays.Count > 0) style.TransitionDelay = delays[0];

            ParseEffects(style, Value);
            return style;
        }

        private static void ParseEffects(UIComputedStyle style, System.Func<string, string> value)
        {
            string radius = value("border-radius");
            string[] longhands = { "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius" };
            string[] parts = string.IsNullOrWhiteSpace(radius) ? null
                : radius.Split('/')[0].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < 4; i++)
            {
                string own = value(longhands[i]);
                if (string.IsNullOrWhiteSpace(own) && parts is { Length: > 0 })
                    own = parts[parts.Length == 1 ? 0 : parts.Length == 2 ? i % 2 : parts.Length == 3 ? (i == 3 ? 1 : i) : i];
                CssLength length = UIStyles.ParseLength(own?.Split(' ')[0]);
                style.Radius[i] = length.IsAuto ? new CssLength(0, LengthUnit.Pixels) : length;
                style.HasRadius |= style.Radius[i].Value > 0;
            }

            style.BoxShadows = UIStyles.ParseBoxShadows(value("box-shadow"));
            style.Transform = UITransform.Parse(value("--v-transform"));

            string origin = value("--v-transform-origin");
            if (!string.IsNullOrWhiteSpace(origin))
            {
                string[] o = origin.Trim().ToLowerInvariant().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                style.OriginX = OriginPart(o[0]);
                style.OriginY = o.Length > 1 ? OriginPart(o[1]) : new CssLength(50, LengthUnit.Percent);
            }

            style.Animations = ParseAnimations(value("--v-animation"));
            style.Blur = BlurOf(value("--v-filter"));
            style.BackdropBlur = BlurOf(value("--v-backdrop-filter"));
            style.Blend = value("--v-mix-blend-mode")?.Trim() switch
            {
                "screen" => UIBlend.Screen,
                "plus-lighter" => UIBlend.Add,
                _ => UIBlend.Normal,
            };
            style.TextGradient = value("--v-background-clip")?.Trim() == "text";
            style.ClipChildren = value("--v-overflow")?.Trim() is "hidden" or "clip";
            if (int.TryParse(value("--v-z-index")?.Trim(), out int z)) style.ZIndex = z;
        }

        private static CssLength OriginPart(string part) => part switch
        {
            "left" or "top" => new CssLength(0, LengthUnit.Percent),
            "right" or "bottom" => new CssLength(100, LengthUnit.Percent),
            "center" => new CssLength(50, LengthUnit.Percent),
            _ => UIStyles.ParseLength(part),
        };

        private static float BlurOf(string filter)
        {
            if (string.IsNullOrWhiteSpace(filter)) return 0;
            int at = filter.IndexOf("blur(", System.StringComparison.OrdinalIgnoreCase);
            if (at < 0) return 0;
            int close = filter.IndexOf(')', at);
            return close < 0 ? 0 : UIStyles.ParsePixels(filter.Substring(at + 5, close - at - 5));
        }

        private static List<AnimationSpec> ParseAnimations(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Trim() == "none") return null;
            var result = new List<AnimationSpec>();
            foreach (string item in UIStyles.SplitTopLevel(text, ','))
            {
                var spec = new AnimationSpec { Iterations = 1, Easing = Easing.Ease };
                int times = 0;
                foreach (string token in UIStyles.SplitTopLevel(item.Trim(), ' '))
                {
                    if (token.Length == 0) continue;
                    string t = token.ToLowerInvariant();
                    if ((t.EndsWith("s") && UIStyles.TryFloat(t.TrimEnd('s').TrimEnd('m'), out _)))
                    {
                        float seconds = UIStyles.ParseTimes(t)[0];
                        if (times++ == 0) spec.Duration = seconds; else spec.Delay = seconds;
                    }
                    else if (t == "infinite") spec.Iterations = float.PositiveInfinity;
                    else if (t == "alternate") spec.Alternate = true;
                    else if (t == "reverse") spec.Reverse = true;
                    else if (t == "alternate-reverse") spec.Alternate = spec.Reverse = true;
                    else if (t == "forwards") spec.FillForwards = true;
                    else if (t == "backwards") spec.FillBackwards = true;
                    else if (t == "both") spec.FillForwards = spec.FillBackwards = true;
                    else if (t is "normal" or "none" or "running") continue;
                    else if (Easing.TryParse(t, out Easing e)) spec.Easing = e;
                    else if (UIStyles.TryFloat(t, out float count)) spec.Iterations = count;
                    else spec.Name = token;
                }
                if (spec.Name != null) result.Add(spec);
            }
            return result.Count > 0 ? result : null;
        }

        /// <summary>Replaces every <c>var(--name, fallback)</c> in a value.</summary>
        internal static string Resolve(string value, System.Func<string, string> find)
        {
            for (int depth = 0; depth < 8 && value != null && value.Contains("var("); depth++)
            {
                int start = value.IndexOf("var(", System.StringComparison.Ordinal), level = 0, end = -1;
                for (int i = start + 3; i < value.Length; i++)
                {
                    if (value[i] == '(') level++;
                    else if (value[i] == ')' && --level == 0) { end = i; break; }
                }
                if (end < 0) break;
                string inside = value.Substring(start + 4, end - start - 4);
                int comma = inside.IndexOf(',');
                string name = (comma < 0 ? inside : inside.Substring(0, comma)).Trim();
                string found = find(name) ?? (comma < 0 ? "" : inside.Substring(comma + 1).Trim());
                value = value.Substring(0, start) + found + value.Substring(end + 1);
            }
            return value;
        }

        private static void ParseTransitions(UIComputedStyle style, string properties, string durations)
        {
            List<float> times = UIStyles.ParseTimes(durations);
            if (times.Count == 0 || string.IsNullOrWhiteSpace(properties)) return;
            string[] names = properties.Split(',');
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i].Trim();
                float duration = times[i % times.Count];
                if (name == "all") { style._transitionAll = duration; continue; }
                if (name == "none") continue;
                style._transitions ??= new Dictionary<string, float>();
                style._transitions[name] = duration;
                // Shorthands animate their longhands.
                if (name == "border-color")
                    foreach (string side in new[] { "top", "right", "bottom", "left" })
                        style._transitions["border-" + side + "-color"] = duration;
                if (name == "inset")
                    foreach (string side in new[] { "top", "right", "bottom", "left" })
                        style._transitions[side] = duration;
            }
        }
    }
}
