using System;
using Microsoft.Xna.Framework;

namespace Vista
{
    public static class UIMotion
    {
        /// <summary>Reduced motion: transitions and animations jump to their end and shader time stops.</summary>
        public static bool Reduced;

        /// <summary>The share of the remaining gap to close this frame, the same result at any frame rate.</summary>
        public static float Damp(float rate, float dt) => Reduced ? 1f : 1f - MathF.Exp(-rate * dt);
    }

    /// <summary>A CSS timing function: maps linear progress 0..1 to eased progress.</summary>
    public readonly struct Easing
    {
        private readonly int _kind; // 0 linear, 1 bezier, 2 steps, 3 spring
        private readonly float _a, _b, _c, _d;

        private Easing(int kind, float a, float b, float c, float d) { _kind = kind; _a = a; _b = b; _c = c; _d = d; }

        public static readonly Easing Linear = default;
        public static readonly Easing Ease = Bezier(0.25f, 0.1f, 0.25f, 1f);
        public static readonly Easing EaseIn = Bezier(0.42f, 0f, 1f, 1f);
        public static readonly Easing EaseOut = Bezier(0f, 0f, 0.58f, 1f);
        public static readonly Easing EaseInOut = Bezier(0.42f, 0f, 0.58f, 1f);
        /// <summary>A strong ease out, the default for entrances.</summary>
        public static readonly Easing Out = Bezier(0.16f, 1f, 0.3f, 1f);

        public static Easing Bezier(float x1, float y1, float x2, float y2) => new Easing(1, x1, y1, x2, y2);

        public float Apply(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            switch (_kind)
            {
                case 1:
                {
                    // Solve x(u) = t by bisection; x is monotonic for valid CSS curves.
                    float low = 0f, high = 1f, u = t;
                    for (int i = 0; i < 20; i++)
                    {
                        float x = Curve(_a, _c, u);
                        if (MathF.Abs(x - t) < 0.0005f) break;
                        if (x < t) low = u; else high = u;
                        u = (low + high) * 0.5f;
                    }
                    return Curve(_b, _d, u);
                }
                case 2: return MathF.Floor(t * _a) / _a;
                case 3:
                {
                    // Damped oscillation that has settled by t = 1. _a = stiffness, _b = damping.
                    float omega = MathF.Sqrt(_a), zeta = _b / (2f * omega);
                    float time = t * 6f / Math.Max(1f, zeta * omega);
                    if (zeta >= 1f) return 1f - MathF.Exp(-omega * time) * (1f + omega * time);
                    float wd = omega * MathF.Sqrt(1f - zeta * zeta);
                    return 1f - MathF.Exp(-zeta * omega * time) * (MathF.Cos(wd * time) + zeta * omega / wd * MathF.Sin(wd * time));
                }
                default: return t;
            }
        }

        private static float Curve(float p1, float p2, float u)
        {
            float v = 1f - u;
            return 3f * v * v * u * p1 + 3f * v * u * u * p2 + u * u * u;
        }

        public static bool TryParse(string text, out Easing easing)
        {
            easing = Ease;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string v = text.Trim().ToLowerInvariant();
            switch (v)
            {
                case "linear": easing = Linear; return true;
                case "ease": return true;
                case "ease-in": easing = EaseIn; return true;
                case "ease-out": easing = EaseOut; return true;
                case "ease-in-out": easing = EaseInOut; return true;
            }
            int open = v.IndexOf('('), close = v.LastIndexOf(')');
            if (open < 0 || close <= open) return false;
            string[] parts = v.Substring(open + 1, close - open - 1).Split(',');
            var n = new float[4];
            for (int i = 0; i < parts.Length && i < 4; i++) UIStyles.TryFloat(parts[i], out n[i]);
            if (v.StartsWith("cubic-bezier")) easing = Bezier(n[0], n[1], n[2], n[3]);
            else if (v.StartsWith("steps")) easing = new Easing(2, Math.Max(1, n[0]), 0, 0, 0);
            else if (v.StartsWith("spring")) easing = new Easing(3, n[0] > 0 ? n[0] : 170, n[1] > 0 ? n[1] : 18, 0, 0);
            else return false;
            return true;
        }
    }

    /// <summary>A damped spring that stays stable at long frames (the step is capped).</summary>
    public struct Spring
    {
        public float Value, Velocity;

        public float Step(float target, float dt, float stiffness = 170f, float damping = 18f)
        {
            if (UIMotion.Reduced) { Velocity = 0; return Value = target; }
            dt = Math.Min(dt, 0.1f);
            while (dt > 0f)
            {
                float step = Math.Min(dt, 1f / 240f);
                Velocity += ((target - Value) * stiffness - Velocity * damping) * step;
                Value += Velocity * step;
                dt -= step;
            }
            return Value;
        }
    }

    public struct Spring2
    {
        public Spring X, Y;
        public Vector2 Value => new Vector2(X.Value, Y.Value);

        public Vector2 Step(Vector2 target, float dt, float stiffness = 170f, float damping = 18f) =>
            new Vector2(X.Step(target.X, dt, stiffness, damping), Y.Step(target.Y, dt, stiffness, damping));
    }

    /// <summary>
    /// The transform parts Vista knows, applied as scale, then rotate, then translate about the origin, whatever order
    /// the CSS lists them in. Angles are in degrees.
    /// </summary>
    public struct UITransform
    {
        public float X, Y, XPercent, YPercent;
        public float ScaleX, ScaleY;
        public float Rotate, RotateX, RotateY;
        public float Perspective;

        public static readonly UITransform Identity = new UITransform { ScaleX = 1, ScaleY = 1 };

        public bool IsIdentity => X == 0 && Y == 0 && XPercent == 0 && YPercent == 0 && ScaleX == 1 && ScaleY == 1 &&
                                  Rotate == 0 && RotateX == 0 && RotateY == 0;

        public static UITransform Combine(in UITransform a, in UITransform b) => new UITransform
        {
            X = a.X + b.X, Y = a.Y + b.Y, XPercent = a.XPercent + b.XPercent, YPercent = a.YPercent + b.YPercent,
            ScaleX = a.ScaleX * b.ScaleX, ScaleY = a.ScaleY * b.ScaleY,
            Rotate = a.Rotate + b.Rotate, RotateX = a.RotateX + b.RotateX, RotateY = a.RotateY + b.RotateY,
            Perspective = b.Perspective > 0 ? b.Perspective : a.Perspective,
        };

        public static UITransform Lerp(in UITransform a, in UITransform b, float t) => new UITransform
        {
            X = MathHelper.Lerp(a.X, b.X, t), Y = MathHelper.Lerp(a.Y, b.Y, t),
            XPercent = MathHelper.Lerp(a.XPercent, b.XPercent, t), YPercent = MathHelper.Lerp(a.YPercent, b.YPercent, t),
            ScaleX = MathHelper.Lerp(a.ScaleX, b.ScaleX, t), ScaleY = MathHelper.Lerp(a.ScaleY, b.ScaleY, t),
            Rotate = MathHelper.Lerp(a.Rotate, b.Rotate, t), RotateX = MathHelper.Lerp(a.RotateX, b.RotateX, t),
            RotateY = MathHelper.Lerp(a.RotateY, b.RotateY, t),
            Perspective = b.Perspective > 0 ? b.Perspective : a.Perspective,
        };

        /// <summary>The matrix about <paramref name="origin"/> (absolute UI units) for a box of <paramref name="size"/>.</summary>
        public Matrix ToMatrix(Vector2 origin, Vector2 size)
        {
            float tx = X + XPercent / 100f * size.X, ty = Y + YPercent / 100f * size.Y;
            Matrix m = Matrix.CreateTranslation(-origin.X, -origin.Y, 0) * Matrix.CreateScale(ScaleX, ScaleY, 1);
            if (Rotate != 0) m *= Matrix.CreateRotationZ(MathHelper.ToRadians(Rotate));
            if (RotateX != 0 || RotateY != 0)
            {
                m *= Matrix.CreateRotationX(MathHelper.ToRadians(RotateX)) * Matrix.CreateRotationY(MathHelper.ToRadians(RotateY));
                Matrix perspective = Matrix.Identity;
                perspective.M34 = -1f / (Perspective > 0 ? Perspective : 1200f);
                m *= perspective;
            }
            m *= Matrix.CreateTranslation(origin.X + tx, origin.Y + ty, 0);
            // No depth: a tilted quad must not be clipped by the near or far plane.
            m.M13 = m.M23 = m.M33 = m.M43 = 0;
            return m;
        }

        /// <summary>Parses "translate(0, -8px) scale(1.04) rotate(3deg) perspective(900px) rotateX(4deg)".</summary>
        public static UITransform Parse(string text)
        {
            UITransform t = Identity;
            if (string.IsNullOrWhiteSpace(text)) return t;
            string v = text.Trim().ToLowerInvariant();
            int at = 0;
            while (at < v.Length)
            {
                int open = v.IndexOf('(', at);
                if (open < 0) break;
                int close = v.IndexOf(')', open);
                if (close < 0) break;
                string name = v.Substring(at, open - at).Trim();
                string[] args = v.Substring(open + 1, close - open - 1).Split(',');
                string first = args[0].Trim(), second = args.Length > 1 ? args[1].Trim() : null;
                switch (name)
                {
                    case "translate": Length(first, ref t.X, ref t.XPercent); if (second != null) Length(second, ref t.Y, ref t.YPercent); break;
                    case "translatex": Length(first, ref t.X, ref t.XPercent); break;
                    case "translatey": Length(first, ref t.Y, ref t.YPercent); break;
                    case "scale": t.ScaleX = Number(first, 1); t.ScaleY = second != null ? Number(second, 1) : t.ScaleX; break;
                    case "scalex": t.ScaleX = Number(first, 1); break;
                    case "scaley": t.ScaleY = Number(first, 1); break;
                    case "rotate": case "rotatez": t.Rotate = Degrees(first); break;
                    case "rotatex": t.RotateX = Degrees(first); break;
                    case "rotatey": t.RotateY = Degrees(first); break;
                    case "perspective": t.Perspective = UIStyles.ParsePixels(first); break;
                }
                at = close + 1;
            }
            return t;
        }

        private static void Length(string text, ref float pixels, ref float percent)
        {
            CssLength length = UIStyles.ParseLength(text);
            if (length.Unit == LengthUnit.Percent) percent = length.Value;
            else if (length.Unit == LengthUnit.Pixels) pixels = length.Value;
        }

        private static float Number(string text, float fallback) => UIStyles.TryFloat(text, out float n) ? n : fallback;

        private static float Degrees(string text)
        {
            if (text.EndsWith("deg") && UIStyles.TryFloat(text[..^3], out float d)) return d;
            if (text.EndsWith("turn") && UIStyles.TryFloat(text[..^4], out float turns)) return turns * 360f;
            return UIStyles.TryFloat(text, out float n) ? n : 0f;
        }
    }
}
