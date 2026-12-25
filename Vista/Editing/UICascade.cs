using System;
using System.Collections.Generic;
using System.Linq;
using AngleSharp.Css;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vista.Editing
{
    /// <summary>One place in the text that sets a property of an element.</summary>
    public sealed class UICascadeEntry
    {
        /// <summary>The rule's index, or -1 for the element's <c>style</c>.</summary>
        public int Rule;
        public UICssDeclaration Declaration;
        /// <summary>The selector as written, or "style".</summary>
        public string Selector;
        /// <summary>The element that has it (an ancestor when inherited).</summary>
        public int Element;
        /// <summary>How many elements the rule matches (1 for a <c>style</c>).</summary>
        public int Matches;
        public bool Inherited;
        /// <summary>The declaration is the property itself, not a shorthand that includes it.</summary>
        public bool Direct;
        public string Value => Declaration.Value;
    }

    /// <summary>Which declarations set each property of each element, winner first, read from the source text.</summary>
    public sealed class UICascade
    {
        private static readonly HashSet<string> Inherits = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "color", "font-family", "letter-spacing", "line-height", "text-align", "text-shadow", "text-transform",
            "visibility", "white-space", "pointer-events",
        };

        public UIXmlSource Xml { get; }
        public UICssSource Css { get; }

        private readonly Dictionary<int, IElement> _elements = new Dictionary<int, IElement>();
        private readonly List<(UICssRule Rule, List<(AngleSharp.Css.Dom.ISelector Selector, string Text)> Parts, HashSet<int> Matches)> _rules =
            new List<(UICssRule, List<(AngleSharp.Css.Dom.ISelector, string)>, HashSet<int>)>();

        public UICascade(string xml, string css)
        {
            Xml = UISource.Xml(xml);
            Css = UISource.Css(css);
            var document = new HtmlParser().ParseDocument(UISource.Preview(Xml));
            foreach (IElement element in document.All)
                if (int.TryParse(element.GetAttribute(UISource.SourceAttribute), out int index)) _elements[index] = element;

            var parser = new CssSelectorParser();
            foreach (UICssRule rule in Css.Rules)
            {
                if (rule.IsAtRule) continue;
                var parts = new List<(AngleSharp.Css.Dom.ISelector, string)>();
                var matches = new HashSet<int>();
                foreach (string part in Split(rule.Selector))
                {
                    var selector = parser.ParseSelector(Rewritten(part));
                    if (selector == null) continue;
                    parts.Add((selector, part));
                    foreach (var pair in _elements)
                        if (selector.Match(pair.Value, null)) matches.Add(pair.Key);
                }
                _rules.Add((rule, parts, matches));
            }
        }

        /// <summary>The elements a rule matches.</summary>
        public IReadOnlyCollection<int> Matches(int rule)
        {
            foreach (var r in _rules)
                if (r.Rule.Index == rule) return r.Matches;
            return Array.Empty<int>();
        }

        /// <summary>The rules that match an element, strongest first.</summary>
        public IReadOnlyList<UICssRule> Rules(int element)
        {
            if (!_elements.TryGetValue(element, out IElement node)) return Array.Empty<UICssRule>();
            return _rules.Where(r => r.Matches.Contains(element))
                .Select(r => (r.Rule, Priority: r.Parts.Where(p => p.Selector.Match(node, null)).Max(p => p.Selector.Specificity)))
                .OrderByDescending(r => r.Priority).ThenByDescending(r => r.Rule.Index)
                .Select(r => r.Rule).ToList();
        }

        /// <summary>
        /// Every declaration that sets <paramref name="property"/> on the element, the winner first: its <c>style</c>,
        /// then matching rules by specificity and order. An inherited property that the element doesn't set comes from
        /// the nearest ancestor that does.
        /// </summary>
        public IReadOnlyList<UICascadeEntry> For(int element, string property)
        {
            var found = new List<UICascadeEntry>();
            for (UIXmlElement e = Xml.Element(element); e != null; e = e.Parent)
            {
                Own(e, property, found);
                if (found.Count > 0 || !Inherits.Contains(property) && !property.StartsWith("--", StringComparison.Ordinal))
                    break;
            }
            foreach (UICascadeEntry entry in found) entry.Inherited = entry.Element != element;
            return found;
        }

        private void Own(UIXmlElement element, string property, List<UICascadeEntry> into)
        {
            string[] names = Sources(property);
            UICssDeclaration Last(UICssRule rule)
            {
                for (int i = rule.Declarations.Count - 1; i >= 0; i--)
                    if (names.Contains(rule.Declarations[i].Name, StringComparer.OrdinalIgnoreCase)) return rule.Declarations[i];
                return null;
            }
            void Add(int rule, UICssDeclaration declaration, string selector, int matches) => into.Add(new UICascadeEntry
            {
                Rule = rule, Declaration = declaration, Selector = selector, Element = element.Index, Matches = matches,
                Direct = string.Equals(declaration.Name, property, StringComparison.OrdinalIgnoreCase),
            });

            if (element.Value("style") is { } style && Last(UISource.Inline(style)) is { } inline) Add(-1, inline, "style", 1);
            foreach (UICssRule rule in Rules(element.Index))
                if (Last(rule) is { } declaration) Add(rule.Index, declaration, rule.Selector, Matches(rule.Index).Count);
        }

        /// <summary>The declaration names that can set a property: itself and its shorthands.</summary>
        public static string[] Sources(string property)
        {
            var names = new List<string> { property };
            string[] parts = property.Split('-');
            if (property.StartsWith("border-", StringComparison.Ordinal) && property.EndsWith("-radius", StringComparison.Ordinal))
                names.Add("border-radius");
            else if (parts[0] == "border" && parts.Length == 3)
                names.AddRange(new[] { "border", "border-" + parts[1], "border-" + parts[2] });
            else if (parts[0] is "margin" or "padding" && parts.Length == 2) names.Add(parts[0]);
            else if (property is "background-color" or "background-image") names.Add("background");
            else if (property.StartsWith("transition-", StringComparison.Ordinal)) names.Add("transition");
            return names.ToArray();
        }

        // Vista's states are classes, so match them the way the game does.
        private static string Rewritten(string selector)
        {
            string rewritten = UICssRewriter.Rewrite(selector + "{}");
            return rewritten.Substring(0, rewritten.Length - 2).Trim();
        }

        private static IEnumerable<string> Split(string selectors)
        {
            int depth = 0, start = 0;
            for (int i = 0; i < selectors.Length; i++)
            {
                if (selectors[i] is '(' or '[') depth++;
                else if (selectors[i] is ')' or ']') depth--;
                else if (selectors[i] == ',' && depth == 0)
                {
                    yield return selectors.Substring(start, i - start).Trim();
                    start = i + 1;
                }
            }
            yield return selectors.Substring(start).Trim();
        }
    }
}
