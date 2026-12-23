using System;
using System.Text;

namespace Vista
{
    /// <summary>
    /// Rewrites CSS before AngleSharp sees it. AngleSharp.Css throws computing <c>translate</c> transforms and drops
    /// properties it doesn't know, so those are renamed to custom properties (<c>--v-transform</c>), which survive in
    /// the cascaded style. <c>:hover</c>, <c>:active</c> and <c>:focus</c> become the classes <c>.v-hover</c>,
    /// <c>.v-active</c> and <c>.v-focus</c>, which Vista's pointer sets.
    /// </summary>
    public static class UICssRewriter
    {
        private static readonly string[] Properties =
            { "transform", "transform-origin", "animation", "filter", "backdrop-filter", "mix-blend-mode", "background-clip", "overflow", "z-index" };

        public static string Rewrite(string css)
        {
            if (string.IsNullOrEmpty(css)) return css;
            css = UIStyles.RewriteRadialGradients(css);
            var result = new StringBuilder(css.Length + 64);
            int i = 0;
            while (i < css.Length)
            {
                char ch = css[i];
                if (ch == '/' && i + 1 < css.Length && css[i + 1] == '*')
                {
                    int end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? css.Length : end + 2;
                    result.Append(css, i, end - i);
                    i = end;
                }
                else if (ch == '"' || ch == '\'')
                {
                    int end = css.IndexOf(ch, i + 1);
                    end = end < 0 ? css.Length : end + 1;
                    result.Append(css, i, end - i);
                    i = end;
                }
                else if (ch == ':' && InSelector(css, i) && Pseudo(css, i + 1, out string pseudo))
                {
                    result.Append(".v-").Append(pseudo);
                    i += 1 + pseudo.Length;
                }
                else if (IsName(ch))
                {
                    int end = i;
                    while (end < css.Length && IsName(css[end])) end++;
                    string word = css.Substring(i, end - i);
                    if (IsDeclaration(css, i, end) && Array.IndexOf(Properties, word.ToLowerInvariant()) >= 0) result.Append("--v-");
                    result.Append(word);
                    i = end;
                }
                else
                {
                    result.Append(ch);
                    i++;
                }
            }
            return result.ToString();
        }

        /// <summary>A whole property name followed by ':', at the start of a declaration.</summary>
        private static bool IsDeclaration(string css, int start, int end)
        {
            while (end < css.Length && char.IsWhiteSpace(css[end])) end++;
            if (end >= css.Length || css[end] != ':') return false;
            int before = start - 1;
            while (before >= 0 && char.IsWhiteSpace(css[before])) before--;
            if (before >= 1 && css[before] == '/' && css[before - 1] == '*') return true;
            return before < 0 || css[before] is '{' or ';';
        }

        /// <summary>A ':' belongs to a selector when a '{' comes before the next ';' or '}'.</summary>
        private static bool InSelector(string css, int at)
        {
            for (int i = at; i < css.Length; i++)
            {
                if (css[i] == '{') return true;
                if (css[i] is ';' or '}') return false;
            }
            return false;
        }

        private static bool Pseudo(string css, int at, out string name)
        {
            foreach (string candidate in new[] { "hover", "active", "focus" })
            {
                if (string.CompareOrdinal(css, at, candidate, 0, candidate.Length) != 0) continue;
                int end = at + candidate.Length;
                if (end < css.Length && IsName(css[end])) continue;
                name = candidate;
                return true;
            }
            name = null;
            return false;
        }

        private static bool IsName(char ch) => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_';
    }
}
