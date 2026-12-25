using System;
using System.Collections.Generic;
using AngleSharp.Css.Dom;
using Microsoft.Xna.Framework;

namespace Vista
{
    /// <summary>Playback state of one entry of an element's <c>animation</c> list.</summary>
    internal sealed class AnimationPlayer
    {
        public string Name;
        public float Time;
    }

    /// <summary>One <c>@keyframes</c> rule: opacity, transform, blur, colour and background colour.</summary>
    internal sealed class Keyframes
    {
        private struct Frame
        {
            public float At;
            public float? Opacity, Blur;
            public UITransform? Transform;
            public Vector4? Color, Background;
        }

        private readonly List<Frame> _frames = new List<Frame>();

        public static Keyframes From(ICssKeyframesRule rule)
        {
            var result = new Keyframes();
            foreach (ICssRule child in rule.Rules)
            {
                if (child is not ICssKeyframeRule keyframe) continue;
                ICssStyleDeclaration style = keyframe.Style;
                string opacity = style.GetPropertyValue("opacity");
                string transform = style.GetPropertyValue("--v-transform");
                string filter = style.GetPropertyValue("--v-filter");
                string color = style.GetPropertyValue("color");
                string background = style.GetPropertyValue("background-color");
                foreach (string key in keyframe.KeyText.Split(','))
                {
                    string k = key.Trim().ToLowerInvariant();
                    var frame = new Frame();
                    if (k == "from") frame.At = 0;
                    else if (k == "to") frame.At = 1;
                    else if (UIStyles.TryFloat(k.TrimEnd('%'), out float percent)) frame.At = percent / 100f;
                    else continue;
                    if (UIStyles.TryFloat(opacity ?? "", out float o)) frame.Opacity = o;
                    if (!string.IsNullOrEmpty(transform)) frame.Transform = UITransform.Parse(transform);
                    if (!string.IsNullOrEmpty(filter))
                    {
                        int open = filter.IndexOf("blur(", StringComparison.OrdinalIgnoreCase), close = filter.IndexOf(')');
                        frame.Blur = open >= 0 && close > open ? UIStyles.ParsePixels(filter.Substring(open + 5, close - open - 5)) : 0;
                    }
                    if (!string.IsNullOrEmpty(color)) frame.Color = UIStyles.ParseColorVector(color);
                    if (!string.IsNullOrEmpty(background)) frame.Background = UIStyles.ParseColorVector(background);
                    result._frames.Add(frame);
                }
            }
            result._frames.Sort((a, b) => a.At.CompareTo(b.At));
            return result;
        }

        public void Apply(in AnimationSpec spec, float time, ref float opacity, ref float blur, ref UITransform transform,
                          ref Vector4 background, ref Vector4 color, bool showEndless = false)
        {
            if (spec.Duration <= 0 || _frames.Count == 0) return;
            float t = time - spec.Delay;
            float raw = t / spec.Duration;
            if (UIMotion.Reduced) raw = !float.IsPositiveInfinity(spec.Iterations) ? spec.Iterations
                : showEndless ? Math.Max(0, raw) : 0;
            else if (t < 0)
            {
                if (!spec.FillBackwards) return;
                raw = 0;
            }
            float iteration = MathF.Floor(raw), progress = raw - iteration;
            if (raw >= spec.Iterations)
            {
                if (!spec.FillForwards) return;
                iteration = MathF.Floor(spec.Iterations);
                progress = spec.Iterations - iteration;
                if (progress == 0) { iteration -= 1; progress = 1; }
            }
            bool reversed = spec.Reverse ^ (spec.Alternate && ((long)iteration & 1) == 1);
            if (reversed) progress = 1 - progress;

            if (Segment(progress, spec.Easing, f => f.Opacity != null, out Frame? a, out Frame? b, out float s))
                opacity = MathHelper.Lerp(a?.Opacity ?? opacity, b?.Opacity ?? opacity, s);
            if (Segment(progress, spec.Easing, f => f.Blur != null, out a, out b, out s))
                blur = MathHelper.Lerp(a?.Blur ?? blur, b?.Blur ?? blur, s);
            if (Segment(progress, spec.Easing, f => f.Transform != null, out a, out b, out s))
                transform = UITransform.Lerp(a?.Transform ?? transform, b?.Transform ?? transform, s);
            if (Segment(progress, spec.Easing, f => f.Color != null, out a, out b, out s))
                color = Vector4.Lerp(a?.Color ?? color, b?.Color ?? color, s);
            if (Segment(progress, spec.Easing, f => f.Background != null, out a, out b, out s))
                background = Vector4.Lerp(a?.Background ?? background, b?.Background ?? background, s);
        }

        /// <summary>The frames around <paramref name="progress"/> that set a property; null = the element's own value.</summary>
        private bool Segment(float progress, Easing easing, Predicate<Frame> has, out Frame? before, out Frame? after, out float t)
        {
            before = after = null;
            foreach (Frame frame in _frames)
            {
                if (!has(frame)) continue;
                if (frame.At <= progress) before = frame;
                else { after = frame; break; }
            }
            float from = before?.At ?? 0, to = after?.At ?? 1;
            t = to > from ? easing.Apply((progress - from) / (to - from)) : 1;
            return before != null || after != null;
        }
    }
}
