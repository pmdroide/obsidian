using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Vista.Editing
{
    /// <summary>The two files of a document.</summary>
    public readonly record struct UITexts(string Xml, string Css);

    /// <summary>One change to the text. Elements and rules are numbered as <see cref="UISource"/> reads the text it is given.</summary>
    public delegate UITexts UIEdit(UITexts texts);

    /// <summary>
    /// Changes that touch only the characters they have to: everything else, line endings, indentation and comments
    /// included, stays byte for byte. New text copies the style around it.
    /// </summary>
    public static class UIEdits
    {
        ////////////////////////////////////////////////////////////////////////////////
        //  XML
        ////////////////////////////////////////////////////////////////////////////////

        public static UIEdit SetAttribute(int element, string name, string value) => t =>
        {
            UIXmlElement e = Element(t.Xml, element);
            return t with { Xml = WithAttribute(t.Xml, e, name, value) };
        };

        public static UIEdit RemoveAttribute(int element, string name) => t =>
        {
            UIXmlElement e = Element(t.Xml, element);
            return t with { Xml = WithoutAttribute(t.Xml, e, name) };
        };

        /// <summary>The element's own text; child elements stay.</summary>
        public static UIEdit SetText(int element, string text) => t =>
        {
            UIXmlSource source = UISource.Xml(t.Xml);
            UIXmlElement e = Element(source, element);
            string escaped = EscapeText(text ?? "");
            UISpan target = new UISpan(e.Content.Start, 0);
            foreach (UIToken token in source.Tokens)
            {
                if (token.Kind != UITokenKind.Text || token.Span.Start < e.Content.Start || token.Span.End > e.Content.End) continue;
                if (e.Children.Any(c => token.Span.Start >= c.Span.Start && token.Span.End <= c.Span.End)) continue;
                string value = token.Span.Of(t.Xml);
                if (value.Trim().Length == 0) continue;
                int lead = value.Length - value.TrimStart().Length;
                target = new UISpan(token.Span.Start + lead, value.Trim().Length);
                break;
            }
            return t with { Xml = Replace(t.Xml, target, escaped) };
        };

        /// <summary>Adds <paramref name="snippet"/> (lines split by '\n') as child number <paramref name="index"/>.</summary>
        public static UIEdit InsertElement(int parent, int index, string snippet) => t =>
            t with { Xml = Inserted(t.Xml, Element(t.Xml, parent), index, snippet) };

        public static UIEdit RemoveElement(int element) => t =>
        {
            UIXmlElement e = Element(t.Xml, element);
            Movable(e);
            return t with { Xml = RemoveLines(t.Xml, e.Span) };
        };

        public static UIEdit MoveElement(int element, int newParent, int index) => t =>
        {
            UIXmlSource source = UISource.Xml(t.Xml);
            UIXmlElement e = Element(source, element), parent = Element(source, newParent);
            Movable(e);
            for (UIXmlElement p = parent; p != null; p = p.Parent)
                if (p == e) throw new InvalidOperationException("An element can't go inside itself.");
            if (parent == e.Parent && index > parent.Children.IndexOf(e)) index--;
            string snippet = Snippet(t.Xml, e);
            string without = RemoveLines(t.Xml, e.Span);
            int shifted = newParent > e.Index ? newParent - Count(e) : newParent;
            return t with { Xml = Inserted(without, Element(without, shifted), index, snippet) };
        };

        /// <summary>A copy after the element; ids in the copy get a number.</summary>
        public static UIEdit Duplicate(int element) => t =>
        {
            UIXmlSource source = UISource.Xml(t.Xml);
            UIXmlElement e = Element(source, element);
            Movable(e);
            string snippet = UniqueIds(Snippet(t.Xml, e), source);
            return t with { Xml = Inserted(t.Xml, e.Parent, e.Parent.Children.IndexOf(e) + 1, snippet) };
        };

        public static UIEdit Wrap(int element, string tag, string attributes = "") => t =>
        {
            UIXmlElement e = Element(t.Xml, element);
            Movable(e);
            string nl = NewlineAt(t.Xml, e.Span.Start), indent = IndentAt(t.Xml, e.Span.Start);
            string open = "<" + tag + (string.IsNullOrEmpty(attributes) ? "" : " " + attributes) + ">";
            string inner = Snippet(t.Xml, e).Replace("\n", nl + indent + "  ");
            return t with { Xml = Replace(t.Xml, e.Span, open + nl + indent + "  " + inner + nl + indent + "</" + tag + ">") };
        };

        /// <summary>Renames a class in the XML and in every selector.</summary>
        public static UIEdit RenameClass(string from, string to) => t => Rename(t, from, to, '.', "class");

        /// <summary>Renames an id in the XML and in every selector. Scripts are not changed.</summary>
        public static UIEdit RenameId(string from, string to) => t => Rename(t, from, to, '#', "id");

        public static UIEdit ReplaceText(string xml, string css) => t => new UITexts(xml ?? t.Xml, css ?? t.Css);

        /// <summary>One declaration of the element's <c>style</c>; a null value removes it.</summary>
        public static UIEdit SetInlineStyle(int element, string name, string value) => t =>
        {
            UIXmlElement e = Element(t.Xml, element);
            string style = e.Value("style") ?? "";
            UICssRule rule = UISource.Inline(style);
            UICssDeclaration declaration = rule.Declaration(name);
            if (value == null)
            {
                if (declaration == null) return t;
                foreach (UICssDeclaration d in rule.Declarations.AsEnumerable().Reverse())
                    if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                        style = style.Remove(d.Span.Start, d.Span.Length);
                style = style.Trim();
            }
            else if (declaration != null) style = Replace(style, declaration.ValueSpan, value);
            else
            {
                string before = style.TrimEnd();
                if (before.Length > 0 && !before.EndsWith(';')) before += ";";
                style = (before.Length > 0 ? before + " " : "") + name + ": " + value + ";";
            }
            return t with
            {
                Xml = style.Length == 0 ? WithoutAttribute(t.Xml, e, "style") : WithAttribute(t.Xml, e, "style", style),
            };
        };

        ////////////////////////////////////////////////////////////////////////////////
        //  CSS
        ////////////////////////////////////////////////////////////////////////////////

        public static UIEdit SetDeclaration(int rule, string name, string value) => t =>
        {
            UICssSource source = UISource.Css(t.Css);
            UICssRule r = Rule(source, rule);
            UICssDeclaration declaration = r.Declaration(name);
            if (declaration != null) return t with { Css = Replace(t.Css, declaration.ValueSpan, value) };
            return t with { Css = AddDeclaration(t.Css, r, name, value) };
        };

        public static UIEdit RemoveDeclaration(int rule, string name) => t =>
        {
            UICssRule r = Rule(UISource.Css(t.Css), rule);
            string css = t.Css;
            foreach (UICssDeclaration d in r.Declarations.AsEnumerable().Reverse())
                if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) css = RemoveLines(css, d.Span);
            return t with { Css = css };
        };

        /// <summary>A new rule at the end, written like most rules of the file.</summary>
        public static UIEdit AddRule(string selector, IReadOnlyList<(string Name, string Value)> declarations) => t =>
        {
            UICssSource source = UISource.Css(t.Css);
            var plain = source.Rules.Where(r => !r.IsAtRule && r.Declarations.Count > 0).ToList();
            bool oneLine = plain.Count > 0 && plain.Count(r => !r.Body.Of(t.Css).Contains('\n')) * 2 > plain.Count;
            string nl = DominantNewline(t.Css);
            var text = new StringBuilder(t.Css);
            if (t.Css.Length > 0 && !t.Css.EndsWith('\n')) text.Append(nl);
            if (oneLine)
            {
                text.Append(selector).Append(" {");
                foreach (var (name, value) in declarations) text.Append(' ').Append(name).Append(": ").Append(value).Append(';');
                text.Append(" }").Append(nl);
            }
            else
            {
                string indent = plain.Where(r => r.Body.Of(t.Css).Contains('\n'))
                    .Select(r => IndentAt(t.Css, r.Declarations[0].Span.Start)).FirstOrDefault() ?? "    ";
                if (t.Css.Length > 0) text.Append(nl);
                text.Append(selector).Append(" {").Append(nl);
                foreach (var (name, value) in declarations)
                    text.Append(indent).Append(name).Append(": ").Append(value).Append(';').Append(nl);
                text.Append('}').Append(nl);
            }
            return t with { Css = text.ToString() };
        };

        public static UIEdit RemoveRule(int rule) => t =>
            t with { Css = RemoveLines(t.Css, Rule(UISource.Css(t.Css), rule).Span) };

        ////////////////////////////////////////////////////////////////////////////////
        //  HELPERS
        ////////////////////////////////////////////////////////////////////////////////

        public static string EscapeText(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string EscapeValue(string value, char quote)
        {
            value = value.Replace("&", "&amp;").Replace("<", "&lt;");
            return quote == '\'' ? value.Replace("'", "&#39;") : value.Replace("\"", "&quot;");
        }

        private static string Replace(string text, UISpan span, string with) =>
            string.Concat(text.AsSpan(0, span.Start), with, text.AsSpan(span.End));

        private static UIXmlElement Element(string xml, int index) => Element(UISource.Xml(xml), index);
        private static UIXmlElement Element(UIXmlSource source, int index) =>
            source.Element(index) ?? throw new InvalidOperationException("There is no element " + index + ".");
        private static UICssRule Rule(UICssSource source, int index) =>
            source.Rule(index) ?? throw new InvalidOperationException("There is no rule " + index + ".");

        private static void Movable(UIXmlElement e)
        {
            if (e.IsWrapper || e.Parent == null) throw new InvalidOperationException($"<{e.Tag}> is the document itself.");
        }

        private static int Count(UIXmlElement e) => 1 + e.Children.Sum(Count);

        private static string WithAttribute(string xml, UIXmlElement e, string name, string value)
        {
            UIXmlAttribute a = e.Attribute(name);
            if (a == null) return xml.Insert(e.AttributeEnd, " " + name + "=\"" + EscapeValue(value, '"') + "\"");
            if (a.Quote == 0) return Replace(xml, a.Span, a.Name + "=\"" + EscapeValue(value, '"') + "\"");
            return Replace(xml, a.ValueSpan, EscapeValue(value, a.Quote));
        }

        private static string WithoutAttribute(string xml, UIXmlElement e, string name)
        {
            UIXmlAttribute a = e.Attribute(name);
            if (a == null) return xml;
            int start = a.Span.Start;
            while (start > 0 && char.IsWhiteSpace(xml[start - 1])) start--;
            return xml.Remove(start, a.Span.End - start);
        }

        public static string NewlineAt(string text, int at)
        {
            int before = at > 0 ? text.LastIndexOf('\n', Math.Min(at, text.Length) - 1) : -1;
            if (before < 0) before = text.IndexOf('\n');
            if (before < 0) return "\n";
            return before > 0 && text[before - 1] == '\r' ? "\r\n" : "\n";
        }

        private static string DominantNewline(string text)
        {
            int all = 0, windows = 0;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == '\n') { all++; if (i > 0 && text[i - 1] == '\r') windows++; }
            return windows * 2 > all ? "\r\n" : "\n";
        }

        private static int LineStart(string text, int at) => at <= 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;

        private static string IndentAt(string text, int at)
        {
            int start = LineStart(text, at), end = start;
            while (end < text.Length && text[end] is ' ' or '\t') end++;
            return text.Substring(start, end - start);
        }

        private static bool StartsItsLine(string text, int at)
        {
            for (int i = LineStart(text, at); i < at; i++)
                if (text[i] is not (' ' or '\t')) return false;
            return true;
        }

        // Removes a range, with its whole lines when nothing else is on them.
        private static string RemoveLines(string text, UISpan span)
        {
            int start = span.Start, end = span.End;
            int after = end;
            while (after < text.Length && text[after] is ' ' or '\t' or '\r') after++;
            bool lineEnds = after >= text.Length || text[after] == '\n';
            if (StartsItsLine(text, start) && lineEnds)
            {
                start = LineStart(text, start);
                end = after < text.Length ? after + 1 : after;
            }
            else
                while (start > 0 && text[start - 1] is ' ' or '\t') start--;
            return text.Remove(start, end - start);
        }

        // The element's text with the indentation of its first line taken off the following ones.
        private static string Snippet(string xml, UIXmlElement e)
        {
            string indent = IndentAt(xml, e.Span.Start);
            string[] lines = e.Span.Of(xml).Replace("\r\n", "\n").Split('\n');
            for (int i = 1; i < lines.Length; i++)
                if (lines[i].StartsWith(indent, StringComparison.Ordinal)) lines[i] = lines[i].Substring(indent.Length);
            return string.Join("\n", lines);
        }

        private static string Inserted(string xml, UIXmlElement parent, int index, string snippet)
        {
            string nl = NewlineAt(xml, parent.Content.Start + 1);
            index = Math.Clamp(index, 0, parent.Children.Count);
            string parentIndent = IndentAt(xml, parent.StartTag.Start);
            string indent = parent.Children.Count > 0 && StartsItsLine(xml, parent.Children[0].Span.Start)
                ? IndentAt(xml, parent.Children[0].Span.Start) : parentIndent + "  ";
            string body = snippet.Replace("\r\n", "\n").Replace("\n", nl + indent);
            if (index < parent.Children.Count)
            {
                UIXmlElement next = parent.Children[index];
                string separator = StartsItsLine(xml, next.Span.Start) ? nl + indent : "";
                return xml.Insert(next.Span.Start, body + separator);
            }
            if (parent.Children.Count > 0)
            {
                UIXmlElement last = parent.Children[^1];
                string separator = StartsItsLine(xml, last.Span.Start) ? nl + indent : "";
                return xml.Insert(last.Span.End, separator + body);
            }
            if (parent.EndTag.Length == 0) throw new InvalidOperationException($"<{parent.Tag}> can't have children.");
            string content = parent.Content.Of(xml);
            string tail = nl + parentIndent;
            return content.Trim().Length == 0
                ? Replace(xml, parent.Content, nl + indent + body + tail)
                : xml.Insert(parent.Content.End, nl + indent + body + tail);
        }

        private static string UniqueIds(string snippet, UIXmlSource document)
        {
            var used = new HashSet<string>(document.Elements.Select(e => e.Id).Where(id => id != null), StringComparer.Ordinal);
            UIXmlSource copy = UISource.Xml(snippet);
            for (int i = copy.Elements.Count - 1; i >= 0; i--)
            {
                UIXmlElement e = copy.Elements[i];
                if (e.Id is not { Length: > 0 } id) continue;
                int n = 2;
                while (!used.Add(id + "-" + n)) n++;
                snippet = WithAttribute(snippet, e, "id", id + "-" + n);
            }
            return snippet;
        }

        private static string AddDeclaration(string css, UICssRule rule, string name, string value)
        {
            string text = name + ": " + value + ";";
            bool multiline = rule.Body.Of(css).Contains('\n');
            if (rule.Declarations.Count == 0)
            {
                if (!multiline) return Replace(css, rule.Body, " " + text + " ");
                return css.Insert(rule.Body.Start, NewlineAt(css, rule.Body.Start + 1) + IndentAt(css, rule.Span.Start) + "    " + text);
            }
            UICssDeclaration last = rule.Declarations[^1];
            int at = last.Span.End;
            if (!last.Semicolon)
            {
                css = css.Insert(at, ";");
                at++;
            }
            if (!multiline || !StartsItsLine(css, last.Span.Start)) return css.Insert(at, " " + text);
            // Keep a comment after the last declaration on its line.
            int end = css.IndexOf('\n', at);
            if (end >= 0)
            {
                if (end > 0 && css[end - 1] == '\r') end--;
                if (Regex.IsMatch(css.Substring(at, end - at), @"^\s*(/\*.*?\*/\s*)*$")) at = end;
            }
            return css.Insert(at, NewlineAt(css, last.Span.Start) + IndentAt(css, last.Span.Start) + text);
        }

        private static UITexts Rename(UITexts t, string from, string to, char prefix, string attribute)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || !Regex.IsMatch(to, @"^[A-Za-z_][\w-]*$"))
                throw new InvalidOperationException($"'{to}' is not a name: letters, digits, - and _, not starting with a digit.");
            string xml = t.Xml;
            UIXmlSource source = UISource.Xml(xml);
            for (int i = source.Elements.Count - 1; i >= 0; i--)
            {
                UIXmlAttribute a = source.Elements[i].Attribute(attribute);
                if (a == null) continue;
                string raw = a.ValueSpan.Of(xml);
                string renamed = Regex.Replace(raw, @"(?<!\S)" + Regex.Escape(from) + @"(?!\S)", to);
                if (renamed != raw) xml = Replace(xml, a.ValueSpan, renamed);
            }

            string css = t.Css;
            UICssSource styles = UISource.Css(css);
            var rules = styles.Rules.Concat(styles.Rules.SelectMany(r => r.Frames)).OrderByDescending(r => r.SelectorSpan.Start);
            var pattern = new Regex(Regex.Escape(prefix + from) + @"(?![\w-])");
            foreach (UICssRule rule in rules)
            {
                string selector = rule.SelectorSpan.Of(css);
                string renamed = pattern.Replace(selector, prefix + to);
                if (renamed != selector) css = Replace(css, rule.SelectorSpan, renamed);
            }
            return new UITexts(xml, css);
        }
    }
}
