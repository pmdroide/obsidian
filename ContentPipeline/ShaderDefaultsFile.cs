using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Obsidian.Shaders
{
    /// <summary>
    /// The default values of a shader's parameters (<c>float Intensity = 1;</c>), read from its source and kept in
    /// a <c>.defaults</c> file beside the built effect: MonoGame loads them as 0 on Vulkan and DirectX 12
    /// (MonoGame #9471). Compiled into the content pipeline and, for shaders built at run time, into the engine.
    /// Only plain numbers are understood, which is all our shaders use; anything else is an error. A global
    /// <c>const</c> without <c>static</c> is a parameter too.
    /// </summary>
    public static class ShaderDefaultsFile
    {
        public const string Extension = ".defaults";

        private static readonly Regex Declaration = new Regex(
            @"^\s*(?:(?:uniform|extern|shared|const|row_major|column_major)\s+)*" +
            @"(?<type>(?:float|half|double|min16float|int|uint|bool)(?:[1-4](?:x[1-4])?)?|matrix)\s+(?<rest>[^(=]*(?:=.*)?)$",
            RegexOptions.Singleline);

        private static readonly Regex Declarator = new Regex(
            @"^\s*(?<name>\w+)\s*(?:\[\s*(?<array>[^\]]*?)\s*\])?\s*(?::\s*[\w()]+\s*)?(?:=\s*(?<value>.+?))?\s*$",
            RegexOptions.Singleline);

        /// <summary>A parameter's default: its values row by row and element by element.</summary>
        public readonly record struct Default(float[] Values, bool IsBool);

        /// <summary>
        /// Parameter name to its default. Parameters that are all 0 are left out, but every <c>bool</c> is listed:
        /// Vulkan loads a bool as an int, so the engine has to be told which they are.
        /// </summary>
        /// <exception cref="InvalidDataException">A default value this cannot read; the message names the file and line.</exception>
        public static Dictionary<string, Default> Read(string shaderFile)
        {
            var text = new StringBuilder();
            var lines = new List<(string File, int Line)>(); // where each line of the text came from
            Include(Path.GetFullPath(shaderFile), text, lines, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return Parse(text.ToString(), lines);
        }

        // One line a parameter: "Name 1 0.5", or "bool Name 1".
        public static void Write(string path, Dictionary<string, Default> defaults) =>
            File.WriteAllLines(path, defaults.OrderBy(d => d.Key, StringComparer.Ordinal)
                .Select(d => (d.Value.IsBool ? "bool " : "") + d.Key + " " +
                             string.Join(" ", d.Value.Values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)))));

        public static Dictionary<string, Default> Load(Stream stream)
        {
            var result = new Dictionary<string, Default>(StringComparer.Ordinal);
            using var reader = new StreamReader(stream);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool isBool = parts.Length > 0 && parts[0] == "bool";
                int name = isBool ? 1 : 0;
                if (parts.Length > name + 1)
                    result[parts[name]] = new Default(parts.Skip(name + 1).Select(p => float.Parse(p, CultureInfo.InvariantCulture)).ToArray(), isBool);
            }
            return result;
        }

        // The source with its includes in place, comments blanked and preprocessor lines left empty.
        private static void Include(string file, StringBuilder text, List<(string, int)> lines, HashSet<string> seen)
        {
            if (!seen.Add(file)) return; // our includes are guarded or included once
            string source = Regex.Replace(File.ReadAllText(file), @"//[^\n]*|/\*.*?\*/",
                m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
            string[] all = source.Replace("\r", "").Split('\n');
            for (int i = 0; i < all.Length; i++)
            {
                string line = all[i].TrimStart();
                if (line.StartsWith('#'))
                {
                    Match include = Regex.Match(line, "^#\\s*include\\s+\"(?<path>[^\"]+)\"");
                    if (include.Success)
                        Include(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), include.Groups["path"].Value)), text, lines, seen);
                    // Macros only continue over lines that end in a backslash.
                    while (all[i].EndsWith('\\') && i + 1 < all.Length) i++;
                    continue;
                }
                text.Append(all[i]).Append('\n');
                lines.Add((file, i + 1));
            }
        }

        private static Dictionary<string, Default> Parse(string text, List<(string File, int Line)> lines)
        {
            var result = new Dictionary<string, Default>(StringComparer.Ordinal);
            var statement = new StringBuilder();
            int parentheses = 0, line = 0, start = 0;
            bool assigns = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') line++;
                if (statement.Length == 0)
                {
                    if (char.IsWhiteSpace(c) || c == '}') continue; // '}' closes a cbuffer
                    start = line;
                }

                if (c == '(') parentheses++;
                else if (c == ')') parentheses--;
                else if (c == '=' && parentheses == 0) assigns = true;

                if (c == '{')
                {
                    string head = statement.ToString();
                    if (Regex.IsMatch(head, @"^\s*(cbuffer|tbuffer)\b")) { statement.Clear(); continue; }
                    // An initializer list is part of its statement; a body, struct or state block is skipped.
                    int depth = 0, end = i;
                    for (; end < text.Length; end++)
                    {
                        if (text[end] == '{') depth++;
                        else if (text[end] == '}' && --depth == 0) break;
                        else if (text[end] == '\n') line++;
                    }
                    if (assigns) statement.Append(text, i, Math.Min(end + 1, text.Length) - i);
                    else statement.Clear();
                    i = end;
                    continue;
                }

                if (c == ';' && parentheses == 0)
                {
                    Read(statement.ToString(), lines[start], result);
                    statement.Clear();
                    assigns = false;
                    continue;
                }
                statement.Append(c);
            }
            return result;
        }

        private static void Read(string statement, (string File, int Line) at, Dictionary<string, Default> result)
        {
            Match declaration = Declaration.Match(statement);
            if (!declaration.Success) return;

            string type = declaration.Groups["type"].Value;
            Match size = Regex.Match(type, @"([1-4])(?:x([1-4]))?$");
            int components = type == "matrix" ? 16
                : !size.Success ? 1
                : int.Parse(size.Groups[1].Value) * (size.Groups[2].Success ? int.Parse(size.Groups[2].Value) : 1);

            foreach (string part in SplitAtCommas(declaration.Groups["rest"].Value))
            {
                Match declarator = Declarator.Match(part);
                if (!declarator.Success && !part.Contains('=')) continue; // no default
                if (declarator.Success && !declarator.Groups["value"].Success)
                {
                    if (type == "bool") result[declarator.Groups["name"].Value] = new Default(new float[1], true);
                    continue;
                }
                string name = declarator.Success ? declarator.Groups["name"].Value : part.Trim();
                var values = new List<float>();
                bool array = declarator.Success && declarator.Groups["array"].Success;
                bool readable = declarator.Success && Numbers(declarator.Groups["value"].Value, values);
                if (readable && array && int.TryParse(declarator.Groups["array"].Value, out int count))
                    readable = values.Count == count * components;
                else if (readable && !array)
                {
                    if (values.Count == 1) values.AddRange(Enumerable.Repeat(values[0], components - 1)); // float3 x = 1;
                    readable = values.Count == components;
                }
                if (!readable)
                    throw new InvalidDataException($"{at.File}({at.Line},1): error : the default value of shader parameter " +
                        $"'{name}' cannot be read. Use plain numbers, such as float4(1, 1, 1, 1), or set it from C#.");
                if (type == "bool" || values.Any(v => v != 0)) result[name] = new Default(values.ToArray(), type == "bool");
            }
        }

        // "1.5f", "true", "float3(1, -2, 3)" or "{ float2(0, 1), float2(1, 0) }".
        private static bool Numbers(string value, List<float> into)
        {
            value = value.Trim();
            if (value == "true" || value == "false") { into.Add(value == "true" ? 1 : 0); return true; }

            Match list = Regex.Match(value, @"^(?:(?:float|half|int|uint|bool)(?:[1-4](?:x[1-4])?)?\s*\((?<items>.*)\)|\{(?<items>.*)\})$",
                RegexOptions.Singleline);
            if (list.Success)
            {
                int before = into.Count;
                foreach (string item in SplitAtCommas(list.Groups["items"].Value))
                    if (item.Trim().Length > 0 && !Numbers(item, into)) return false;
                // float4(1) repeats its one number.
                Match size = Regex.Match(value, @"^\w+?([1-4])\s*\(");
                if (size.Success && into.Count - before == 1)
                    into.AddRange(Enumerable.Repeat(into[before], int.Parse(size.Groups[1].Value) - 1));
                return true;
            }

            string[] quotient = value.Split('/'); // 1.0f / 1280.0f
            if (quotient.Length == 2)
            {
                if (!Number(quotient[0], out float top) || !Number(quotient[1], out float bottom) || bottom == 0) return false;
                into.Add(top / bottom);
                return true;
            }

            if (!Number(value, out float number)) return false;
            into.Add(number);
            return true;
        }

        private static bool Number(string text, out float number) =>
            float.TryParse(text.Trim().TrimEnd('f', 'F', 'h', 'H'), NumberStyles.Float, CultureInfo.InvariantCulture, out number);

        private static IEnumerable<string> SplitAtCommas(string text)
        {
            int depth = 0, from = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] is '(' or '{') depth++;
                else if (text[i] is ')' or '}') depth--;
                else if (text[i] == ',' && depth == 0)
                {
                    yield return text.Substring(from, i - from);
                    from = i + 1;
                }
            }
            yield return text.Substring(from);
        }
    }
}
