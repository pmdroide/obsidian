using System;
using System.Collections.Generic;
using System.Text;

namespace Vista.Editing
{
    public readonly record struct UISpan(int Start, int Length)
    {
        public int End => Start + Length;
        public string Of(string text) => text.Substring(Start, Length);
    }

    public sealed record UIProblem(string File, int Line, int Column, string Message)
    {
        public override string ToString() => $"{File}({Line},{Column}): {Message}";
    }

    public enum UITokenKind { Text, StartTag, EndTag, Comment, Other }

    public readonly record struct UIToken(UITokenKind Kind, UISpan Span);

    public sealed class UIXmlAttribute
    {
        public string Name;
        /// <summary>Decoded value.</summary>
        public string Value;
        /// <summary>From the name to the closing quote.</summary>
        public UISpan Span;
        /// <summary>Inside the quotes (empty for an attribute without a value).</summary>
        public UISpan ValueSpan;
        /// <summary>'"', '\'' or 0 (unquoted or no value).</summary>
        public char Quote;
    }

    public sealed class UIXmlElement
    {
        /// <summary>Position in document order; <c>data-v-src</c> in the preview.</summary>
        public int Index;
        public string Tag;
        public UIXmlElement Parent;
        public readonly List<UIXmlElement> Children = new List<UIXmlElement>();
        public readonly List<UIXmlAttribute> Attributes = new List<UIXmlAttribute>();
        public UISpan StartTag;
        /// <summary>Length 0 when there is no end tag.</summary>
        public UISpan EndTag;
        /// <summary>Between the tags.</summary>
        public UISpan Content;
        /// <summary>The element from its '&lt;' to the end of its end tag.</summary>
        public UISpan Span;
        /// <summary>Where a new attribute goes: after the last one (or the tag name).</summary>
        public int AttributeEnd;

        public UIXmlAttribute Attribute(string name)
        {
            foreach (UIXmlAttribute a in Attributes)
                if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }
        public string Value(string name) => Attribute(name)?.Value;
        public string Id => Value("id");
        public string[] Classes => (Value("class") ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        /// <summary>The document wrappers, which are never picked, moved or removed.</summary>
        public bool IsWrapper => Tag is "body" or "html" or "head";
        public override string ToString() => $"<{Tag}{(Id != null ? " #" + Id : "")}> ({Index})";
    }

    public sealed class UIXmlSource
    {
        public string Text;
        /// <summary>Covers the whole text, in order.</summary>
        public readonly List<UIToken> Tokens = new List<UIToken>();
        public readonly List<UIXmlElement> Elements = new List<UIXmlElement>();
        public readonly List<UIXmlElement> Roots = new List<UIXmlElement>();
        public readonly List<UIProblem> Problems = new List<UIProblem>();

        public UIXmlElement Element(int index) => index >= 0 && index < Elements.Count ? Elements[index] : null;
    }

    public sealed class UICssDeclaration
    {
        public string Name, Value;
        public UISpan NameSpan, ValueSpan;
        /// <summary>From the name to the ';' (or the value's end).</summary>
        public UISpan Span;
        public bool Semicolon;
    }

    public sealed class UICssRule
    {
        public int Index;
        /// <summary>The selector (or "@keyframes name", or a frame's "50%"), trimmed.</summary>
        public string Selector;
        public UISpan SelectorSpan;
        /// <summary>Inside the braces.</summary>
        public UISpan Body;
        /// <summary>From the selector to the closing brace.</summary>
        public UISpan Span;
        public readonly List<UICssDeclaration> Declarations = new List<UICssDeclaration>();
        /// <summary>Rules inside an at-rule (keyframes).</summary>
        public readonly List<UICssRule> Frames = new List<UICssRule>();
        /// <summary>The keyframes this frame belongs to, or null.</summary>
        public UICssRule Parent;
        public bool IsAtRule => Selector.StartsWith("@", StringComparison.Ordinal);

        public UICssDeclaration Declaration(string name)
        {
            // The last one wins, as in the cascade.
            for (int i = Declarations.Count - 1; i >= 0; i--)
                if (string.Equals(Declarations[i].Name, name, StringComparison.OrdinalIgnoreCase)) return Declarations[i];
            return null;
        }
        public override string ToString() => Selector;
    }

    public sealed class UICssSource
    {
        public string Text;
        /// <summary>Top-level rules in order; keyframe stops are in their rule's <see cref="UICssRule.Frames"/>.</summary>
        public readonly List<UICssRule> Rules = new List<UICssRule>();
        public readonly List<UISpan> Comments = new List<UISpan>();
        public readonly List<UIProblem> Problems = new List<UIProblem>();

        public UICssRule Rule(int index) => index >= 0 && index < Rules.Count ? Rules[index] : null;
    }

    /// <summary>
    /// Reads a Vista document's text without changing it: every element, attribute, rule and declaration with its
    /// character range, so an editor can replace just those characters. Never throws on broken input.
    /// </summary>
    public static class UISource
    {
        public const string SourceAttribute = "data-v-src";

        private static readonly HashSet<string> Void = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "area", "base", "br", "col", "embed", "hr", "img", "image", "input", "link", "meta", "source", "track", "wbr" };
        // HTML reads <image> as <img>, which has no content.

        public static UIXmlSource Xml(string text)
        {
            text ??= "";
            var source = new UIXmlSource { Text = text };
            var open = new List<UIXmlElement>();
            int i = 0, textStart = 0;

            void Flush(int upTo)
            {
                if (upTo > textStart) source.Tokens.Add(new UIToken(UITokenKind.Text, new UISpan(textStart, upTo - textStart)));
            }
            void Token(UITokenKind kind, int start, int end)
            {
                Flush(start);
                source.Tokens.Add(new UIToken(kind, new UISpan(start, end - start)));
                textStart = i = end;
            }
            void Close(UIXmlElement element, int contentEnd, UISpan endTag)
            {
                element.Content = new UISpan(element.StartTag.End, Math.Max(0, contentEnd - element.StartTag.End));
                element.EndTag = endTag;
                element.Span = new UISpan(element.StartTag.Start,
                    (endTag.Length > 0 ? endTag.End : contentEnd) - element.StartTag.Start);
            }

            while (i < text.Length)
            {
                if (text[i] != '<') { i++; continue; }
                if (Starts(text, i, "<!--"))
                {
                    int end = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    if (end < 0) Problem(source.Problems, "xml", text, i, "this comment is never closed");
                    Token(UITokenKind.Comment, i, end < 0 ? text.Length : end + 3);
                }
                else if (i + 1 < text.Length && (text[i + 1] == '!' || text[i + 1] == '?'))
                {
                    int end = text.IndexOf('>', i);
                    Token(UITokenKind.Other, i, end < 0 ? text.Length : end + 1);
                }
                else if (i + 2 < text.Length && text[i + 1] == '/' && char.IsLetter(text[i + 2]))
                {
                    int start = i, n = i + 2;
                    while (n < text.Length && IsTagName(text[n])) n++;
                    string name = text.Substring(i + 2, n - i - 2);
                    int end = text.IndexOf('>', n);
                    end = end < 0 ? text.Length : end + 1;
                    Token(UITokenKind.EndTag, start, end);
                    int at = open.FindLastIndex(e => string.Equals(e.Tag, name, StringComparison.OrdinalIgnoreCase));
                    if (at < 0)
                    {
                        Problem(source.Problems, "xml", text, start, $"</{name}> closes nothing");
                        continue;
                    }
                    for (int k = open.Count - 1; k > at; k--)
                    {
                        Problem(source.Problems, "xml", text, open[k].StartTag.Start, $"<{open[k].Tag}> is not closed");
                        Close(open[k], start, default);
                        open.RemoveAt(k);
                    }
                    Close(open[at], start, new UISpan(start, end - start));
                    open.RemoveAt(at);
                }
                else if (i + 1 < text.Length && char.IsLetter(text[i + 1]))
                {
                    var element = new UIXmlElement { Index = source.Elements.Count };
                    int start = i, p = i + 1;
                    while (p < text.Length && IsTagName(text[p])) p++;
                    element.Tag = text.Substring(i + 1, p - i - 1).ToLowerInvariant();
                    element.AttributeEnd = p;
                    bool selfClosed = false, finished = false;
                    while (p < text.Length)
                    {
                        char ch = text[p];
                        if (ch == '>') { p++; finished = true; break; }
                        if (ch == '/' && p + 1 < text.Length && text[p + 1] == '>') { p += 2; selfClosed = finished = true; break; }
                        if (char.IsWhiteSpace(ch) || ch == '/') { p++; continue; }
                        var attribute = new UIXmlAttribute();
                        int nameStart = p;
                        while (p < text.Length && !char.IsWhiteSpace(text[p]) && text[p] != '=' && text[p] != '>' &&
                               !(text[p] == '/' && p + 1 < text.Length && text[p + 1] == '>')) p++;
                        if (p == nameStart) { p++; continue; }
                        attribute.Name = text.Substring(nameStart, p - nameStart);
                        int after = p;
                        while (after < text.Length && char.IsWhiteSpace(text[after])) after++;
                        attribute.Value = "";
                        attribute.ValueSpan = new UISpan(p, 0);
                        if (after < text.Length && text[after] == '=')
                        {
                            after++;
                            while (after < text.Length && char.IsWhiteSpace(text[after])) after++;
                            if (after < text.Length && (text[after] == '"' || text[after] == '\''))
                            {
                                attribute.Quote = text[after];
                                int end = text.IndexOf(text[after], after + 1);
                                if (end < 0)
                                {
                                    Problem(source.Problems, "xml", text, after, "this value's quote is never closed");
                                    end = text.Length;
                                }
                                attribute.ValueSpan = new UISpan(after + 1, end - after - 1);
                                p = Math.Min(text.Length, end + 1);
                            }
                            else
                            {
                                int end = after;
                                while (end < text.Length && !char.IsWhiteSpace(text[end]) && text[end] != '>') end++;
                                attribute.ValueSpan = new UISpan(after, end - after);
                                p = end;
                            }
                            attribute.Value = Decode(attribute.ValueSpan.Of(text));
                        }
                        attribute.Span = new UISpan(nameStart, p - nameStart);
                        element.AttributeEnd = p;
                        element.Attributes.Add(attribute);
                    }
                    if (!finished) Problem(source.Problems, "xml", text, start, $"<{element.Tag}> has no '>'");
                    element.StartTag = new UISpan(start, p - start);
                    Token(UITokenKind.StartTag, start, p);
                    element.Parent = open.Count > 0 ? open[open.Count - 1] : null;
                    (element.Parent?.Children ?? source.Roots).Add(element);
                    source.Elements.Add(element);
                    if (Void.Contains(element.Tag)) Close(element, p, default);
                    else
                    {
                        // HTML ignores the slash: the elements after it end up inside.
                        if (selfClosed) Problem(source.Problems, "xml", text, start,
                            $"<{element.Tag} /> does not close in HTML, write <{element.Tag}></{element.Tag}>");
                        open.Add(element);
                    }
                }
                else i++;
            }
            Flush(text.Length);
            for (int k = open.Count - 1; k >= 0; k--)
            {
                if (!open[k].IsWrapper)
                    Problem(source.Problems, "xml", text, open[k].StartTag.Start, $"<{open[k].Tag}> is not closed");
                Close(open[k], text.Length, default);
            }
            return source;
        }

        /// <summary>The document with <c>data-v-src="index"</c> on every start tag, for the preview copy only.</summary>
        public static string Preview(string xml) => Preview(Xml(xml));

        public static string Preview(UIXmlSource source)
        {
            var result = new StringBuilder(source.Text.Length + source.Elements.Count * 18);
            int copied = 0;
            foreach (UIXmlElement element in source.Elements)
            {
                int at = element.StartTag.Start + 1 + element.Tag.Length;
                result.Append(source.Text, copied, at - copied).Append(' ').Append(SourceAttribute).Append("=\"")
                      .Append(element.Index).Append('"');
                copied = at;
            }
            return result.Append(source.Text, copied, source.Text.Length - copied).ToString();
        }

        public static UICssSource Css(string text)
        {
            text ??= "";
            var source = new UICssSource { Text = text };
            int i = 0;
            Rules(source, ref i, source.Rules, null);
            return source;
        }

        /// <summary>The declarations of a <c>style="..."</c> value, with ranges inside that value.</summary>
        public static UICssRule Inline(string style)
        {
            style ??= "";
            var source = new UICssSource { Text = style };
            var rule = new UICssRule { Selector = "", Body = new UISpan(0, style.Length), Span = new UISpan(0, style.Length) };
            int i = 0;
            Declarations(source, ref i, rule, false);
            return rule;
        }

        private static void Rules(UICssSource source, ref int i, List<UICssRule> into, UICssRule parent)
        {
            string text = source.Text;
            while (true)
            {
                Skip(source, ref i);
                if (i >= text.Length)
                {
                    if (parent != null) Problem(source.Problems, "css", text, parent.Span.Start, "a '}' is missing");
                    return;
                }
                if (text[i] == '}')
                {
                    if (parent != null) return;
                    Problem(source.Problems, "css", text, i, "'}' without a '{'");
                    i++;
                    continue;
                }
                int start = i;
                int end = Scan(source, i, '{', ';', '}');
                if (end >= text.Length || text[end] != '{')
                {
                    // "@import ...;" or text that is not a rule.
                    if (text[start] != '@') Problem(source.Problems, "css", text, start, "a '{' is missing");
                    i = end < text.Length ? end + 1 : end;
                    continue;
                }
                int selectorEnd = TrimEnd(text, start, end);
                var rule = new UICssRule
                {
                    Selector = StripComments(text.Substring(start, selectorEnd - start)),
                    SelectorSpan = new UISpan(start, selectorEnd - start),
                    Span = new UISpan(start, text.Length - start),
                    Parent = parent,
                    Index = into.Count,
                };
                i = end + 1;
                into.Add(rule);
                if (rule.IsAtRule) Rules(source, ref i, rule.Frames, rule);
                else Declarations(source, ref i, rule, true);
                int close = i < text.Length && text[i] == '}' ? i : text.Length;
                rule.Body = new UISpan(end + 1, close - end - 1);
                if (close < text.Length) i = close + 1;
                else if (!rule.IsAtRule) Problem(source.Problems, "css", text, start, "a '}' is missing");
                rule.Span = new UISpan(start, i - start);
            }
        }

        // Stops at the rule's '}' (braced) or at the end.
        private static void Declarations(UICssSource source, ref int i, UICssRule rule, bool braced)
        {
            string text = source.Text;
            while (true)
            {
                Skip(source, ref i);
                if (i >= text.Length || braced && text[i] == '}') return;
                if (text[i] == ';' || text[i] == '}') { i++; continue; }
                int start = i;
                int colon = Scan(source, i, ':', ';', '}', '{');
                if (colon >= text.Length || text[colon] != ':')
                {
                    Problem(source.Problems, "css", text, start, "a ':' is missing");
                    i = colon < text.Length && text[colon] != '}' ? colon + 1 : colon;
                    continue;
                }
                int valueStart = colon + 1;
                Skip(source, ref valueStart);
                int end = Scan(source, valueStart, ';', '}');
                int valueEnd = TrimEnd(text, valueStart, end);
                int nameEnd = TrimEnd(text, start, colon);
                bool semicolon = end < text.Length && text[end] == ';';
                rule.Declarations.Add(new UICssDeclaration
                {
                    Name = text.Substring(start, nameEnd - start),
                    Value = text.Substring(valueStart, valueEnd - valueStart),
                    NameSpan = new UISpan(start, nameEnd - start),
                    ValueSpan = new UISpan(valueStart, valueEnd - valueStart),
                    Span = new UISpan(start, (semicolon ? end + 1 : valueEnd) - start),
                    Semicolon = semicolon,
                });
                i = semicolon ? end + 1 : end;
            }
        }

        // The first of the stop characters at or after i, outside quotes, brackets and comments.
        private static int Scan(UICssSource source, int i, params char[] stops)
        {
            string text = source.Text;
            int depth = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                if (Starts(text, i, "/*")) { Comment(source, ref i); continue; }
                if (ch == '"' || ch == '\'')
                {
                    int end = i + 1;
                    while (end < text.Length && text[end] != ch) end += text[end] == '\\' ? 2 : 1;
                    if (end >= text.Length)
                    {
                        Problem(source.Problems, "css", text, i, "this quote is never closed");
                        return text.Length;
                    }
                    i = end + 1;
                    continue;
                }
                if (ch == '(' || ch == '[') depth++;
                else if ((ch == ')' || ch == ']') && depth > 0) depth--;
                else if (depth == 0 && Array.IndexOf(stops, ch) >= 0) return i;
                i++;
            }
            return text.Length;
        }

        private static void Skip(UICssSource source, ref int i)
        {
            string text = source.Text;
            while (i < text.Length)
            {
                if (char.IsWhiteSpace(text[i])) i++;
                else if (Starts(text, i, "/*")) Comment(source, ref i);
                else return;
            }
        }

        private static void Comment(UICssSource source, ref int i)
        {
            int end = source.Text.IndexOf("*/", i + 2, StringComparison.Ordinal);
            if (end < 0) Problem(source.Problems, "css", source.Text, i, "this comment is never closed");
            end = end < 0 ? source.Text.Length : end + 2;
            var span = new UISpan(i, end - i);
            if (!source.Comments.Contains(span)) source.Comments.Add(span);
            i = end;
        }

        // The end of the text before 'end', without trailing space and comments.
        private static int TrimEnd(string text, int start, int end)
        {
            while (true)
            {
                while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
                if (end - start >= 4 && text[end - 1] == '/' && text[end - 2] == '*')
                {
                    int open = text.LastIndexOf("/*", end - 3, StringComparison.Ordinal);
                    if (open >= start) { end = open; continue; }
                }
                return end;
            }
        }

        private static string StripComments(string text) =>
            System.Text.RegularExpressions.Regex.Replace(text, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline).Trim();

        public static string Decode(string value) =>
            value.IndexOf('&') < 0 ? value : System.Net.WebUtility.HtmlDecode(value);

        private static bool Starts(string text, int at, string what) =>
            string.CompareOrdinal(text, at, what, 0, what.Length) == 0;

        private static bool IsTagName(char ch) => char.IsLetterOrDigit(ch) || ch is '-' or '_' or ':' or '.';

        /// <summary>Line and column (from 1) of a character.</summary>
        public static (int Line, int Column) Position(string text, int at)
        {
            int line = 1, column = 1;
            for (int i = 0; i < at && i < text.Length; i++)
                if (text[i] == '\n') { line++; column = 1; }
                else column++;
            return (line, column);
        }

        private static void Problem(List<UIProblem> into, string file, string text, int at, string message)
        {
            var (line, column) = Position(text, at);
            var problem = new UIProblem(file, line, column, message);
            if (!into.Contains(problem)) into.Add(problem);
        }
    }
}
