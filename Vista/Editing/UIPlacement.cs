using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Vista.Editing
{
    /// <summary>An element to move or resize: how far each edge of its box goes, in UI units.</summary>
    public sealed class UIMove
    {
        public int Element;
        public float Left, Top, Right, Bottom;
        /// <summary>The parent's box and the element's, as laid out, in UI units.</summary>
        public float ParentWidth, ParentHeight, Width, Height;
    }

    public enum UIAnchor { Start, Center, End }

    public sealed class UIPlan
    {
        public readonly List<UIEdit> Edits = new List<UIEdit>();
        /// <summary>Things the person should know: what was left alone or written where.</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>The most elements one changed rule applies to.</summary>
        public int Affects = 1;
    }

    /// <summary>
    /// Turns moves and resizes into CSS that keeps the author's units and anchors: what is held from the right stays held
    /// from the right, percentages stay percentages, and a centred <c>left: 50%</c> keeps its percentage and moves its margin.
    /// </summary>
    public static class UIPlacement
    {
        private sealed class Value
        {
            public UICascadeEntry Entry;
            public float Number;
            public bool Percent, Formula;
            public bool Set => Entry != null;
        }

        /// <param name="onlyThis">Write to the element's <c>style</c> instead of a rule it may share.</param>
        public static UIPlan Move(UICascade cascade, IReadOnlyList<UIMove> moves, bool onlyThis)
        {
            var plan = new UIPlan();
            foreach (UIMove move in moves)
            {
                bool shared = SharesRule(cascade, move.Element, moves);
                Axis(cascade, plan, move, move.Left, move.Right, move.ParentWidth, move.Width, "left", "right", "width", "margin-left",
                    onlyThis || shared);
                Axis(cascade, plan, move, move.Top, move.Bottom, move.ParentHeight, move.Height, "top", "bottom", "height", "margin-top",
                    onlyThis || shared);
                if (shared && !onlyThis) Note(plan, "Selected elements share a rule, so each was written to its own style.");
            }
            return plan;
        }

        /// <summary>Holds the element from another side of its parent without moving it. <paramref name="position"/> is where it is now.</summary>
        public static UIPlan Anchor(UICascade cascade, int element, bool horizontal, UIAnchor anchor, float position, float size,
            float parentSize, float parentWidth, bool onlyThis)
        {
            var plan = new UIPlan();
            string start = horizontal ? "left" : "top", end = horizontal ? "right" : "bottom",
                margin = horizontal ? "margin-left" : "margin-top", length = horizontal ? "width" : "height";
            Value s = Read(cascade, element, start), e = Read(cascade, element, end), m = Read(cascade, element, margin),
                l = Read(cascade, element, length);
            if (!l.Set) Write(cascade, plan, element, length, l, Px(size), onlyThis);
            if (anchor == UIAnchor.End)
            {
                Write(cascade, plan, element, end, e, Px(parentSize - position - size), onlyThis);
                if (s.Set) Write(cascade, plan, element, start, s, "auto", onlyThis);
                if (m.Set) Write(cascade, plan, element, margin, m, "0px", onlyThis);
            }
            else
            {
                bool centre = anchor == UIAnchor.Center;
                Write(cascade, plan, element, start, s, centre ? "50%" : Px(position), onlyThis);
                if (centre) Write(cascade, plan, element, margin, m, Px(position - parentSize * 0.5f), onlyThis);
                else if (m.Set) Write(cascade, plan, element, margin, m, "0px", onlyThis);
                if (e.Set) Write(cascade, plan, element, end, e, "auto", onlyThis);
            }
            return plan;
        }

        /// <summary>Writes one property where its value comes from now.</summary>
        public static UIPlan Set(UICascade cascade, int element, string property, string value, bool onlyThis)
        {
            var plan = new UIPlan();
            Write(cascade, plan, element, property, Read(cascade, element, property), value, onlyThis);
            return plan;
        }

        private static void Axis(UICascade cascade, UIPlan plan, UIMove move, float near, float far, float parent, float size,
            string start, string end, string length, string margin, bool inline)
        {
            if (MathF.Abs(near) < 0.05f && MathF.Abs(far) < 0.05f) return;
            int id = move.Element;
            Value s = Read(cascade, id, start), e = Read(cascade, id, end), l = Read(cascade, id, length), m = Read(cascade, id, margin);
            // Percent margins are of the parent's width, in both directions.
            float marginBase = move.ParentWidth;
            bool resized = MathF.Abs(far - near) >= 0.05f;

            void Add(string property, Value value, float delta, float whole)
            {
                if (MathF.Abs(delta) < 0.05f) return;
                if (value.Formula)
                {
                    Note(plan, $"{property} is '{value.Entry.Value}', a formula: it was left as it is.");
                    return;
                }
                string text = value.Percent && whole > 0
                    ? Number(value.Number + delta / whole * 100f, 2) + "%"
                    : Px(value.Number + delta);
                Write(cascade, plan, id, property, value, text, inline);
            }

            bool stretched = s.Set && e.Set && !l.Set;
            if (stretched)
            {
                Add(start, s, near, parent);
                Add(end, e, -far, parent);
                return;
            }
            if (s.Set)
            {
                if (s.Percent && m.Set) Add(margin, m, near, marginBase);
                else Add(start, s, near, parent);
            }
            else if (e.Set) Add(end, e, -far, parent);
            else if (m.Set) Add(margin, m, near, marginBase);
            else Add(start, s, near, parent);

            if (!resized) return;
            if (!l.Set) Write(cascade, plan, id, length, l, Px(size + far - near), inline);
            else Add(length, l, far - near, parent);
        }

        // "auto" and nothing are the same: not set.
        private static Value Read(UICascade cascade, int element, string property)
        {
            UICascadeEntry entry = cascade.For(element, property).FirstOrDefault();
            var value = new Value();
            if (entry == null) return value;
            string text = entry.Value.Replace("!important", "").Trim();
            if (!entry.Direct)
            {
                // A shorthand: take this side's part of "margin: a b c d".
                string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                int side = property.EndsWith("-top") ? 0 : property.EndsWith("-right") ? 1 : property.EndsWith("-bottom") ? 2 : 3;
                text = parts.Length == 0 || text.Contains('(') ? text
                    : parts[side < parts.Length ? side : side == 3 && parts.Length > 1 ? 1 : 0];
            }
            if (text == "auto") return value;
            value.Entry = entry;
            value.Percent = text.EndsWith("%", StringComparison.Ordinal);
            string number = value.Percent ? text.Substring(0, text.Length - 1)
                : text.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? text.Substring(0, text.Length - 2) : text;
            value.Formula = !float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value.Number);
            return value;
        }

        private static void Write(UICascade cascade, UIPlan plan, int element, string property, Value value, string text, bool inline)
        {
            UICascadeEntry entry = value.Entry ?? cascade.For(element, property).FirstOrDefault();
            UIXmlElement node = cascade.Xml.Element(element);
            if (inline || entry?.Rule == -1)
            {
                plan.Edits.Add(UIEdits.SetInlineStyle(element, property, text));
                return;
            }
            UICssRule rule = entry != null && !entry.Inherited ? cascade.Css.Rule(entry.Rule)
                // Nothing sets it yet: join the rule that places the element, else its strongest.
                : cascade.Rules(element).Where(r => r.Declaration("left") != null || r.Declaration("top") != null ||
                      r.Declaration("width") != null || r.Declaration("height") != null).FirstOrDefault()
                  ?? cascade.Rules(element).FirstOrDefault(r => !r.Selector.Contains(':'));
            if (rule == null)
            {
                if (node.Id is { Length: > 0 } id) AddToNewRule(plan, "#" + id, property, text);
                else plan.Edits.Add(UIEdits.SetInlineStyle(element, property, text));
                return;
            }
            plan.Affects = Math.Max(plan.Affects, cascade.Matches(rule.Index).Count);
            // A shorthand later in the rule would win over an earlier longhand: put the longhand after it.
            if (entry != null && !entry.Direct && entry.Rule == rule.Index && rule.Declaration(property) != null)
                plan.Edits.Add(UIEdits.RemoveDeclaration(rule.Index, property));
            plan.Edits.Add(UIEdits.SetDeclaration(rule.Index, property, text));
        }

        // Several properties for an element without rules end up in one new rule.
        private static void AddToNewRule(UIPlan plan, string selector, string property, string value) =>
            plan.Edits.Add(texts =>
            {
                UICssRule rule = UISource.Css(texts.Css).Rules.LastOrDefault(r => r.Selector == selector);
                return rule == null ? UIEdits.AddRule(selector, new[] { (property, value) })(texts)
                    : UIEdits.SetDeclaration(rule.Index, property, value)(texts);
            });

        // Does another element being moved get its position from the same rule?
        private static bool SharesRule(UICascade cascade, int element, IReadOnlyList<UIMove> moves)
        {
            if (moves.Count < 2) return false;
            foreach (string property in new[] { "left", "top", "right", "bottom", "margin-left", "margin-top" })
            {
                int rule = cascade.For(element, property).FirstOrDefault()?.Rule ?? -1;
                if (rule >= 0 && moves.Any(m => m.Element != element && cascade.Matches(rule).Contains(m.Element))) return true;
            }
            return false;
        }

        private static void Note(UIPlan plan, string note)
        {
            if (!plan.Notes.Contains(note)) plan.Notes.Add(note);
        }

        private static string Number(float value, int decimals)
        {
            float rounded = MathF.Round(value, decimals);
            if (MathF.Abs(rounded - MathF.Round(rounded)) < 0.05f && decimals == 1) rounded = MathF.Round(rounded);
            return (rounded == 0 ? 0 : rounded).ToString("0.##", CultureInfo.InvariantCulture);
        }

        public static string Px(float value) => Number(value, 1) + "px";
    }
}
