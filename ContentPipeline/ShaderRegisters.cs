using System.Text;
using System.Text.RegularExpressions;

namespace Obsidian.Shaders
{
    /// <summary>
    /// Rewrites a shader's textures and samplers for MonoGame 3.8.6.1 on Vulkan:
    /// <list type="bullet">
    /// <item>A resource without <c>register</c> is read as slot -32 (shown as 224), and the first draw throws.</item>
    /// <item>A texture and its sampler only bind when both have the same slot. So every sampled texture gets its own
    /// sampler (a copy, if several textures shared one), and a texture read through two samplers is declared twice,
    /// the second time as <c>sampler__texture</c>.</item>
    /// <item>A texture that is only <c>Load</c>ed gets no binding at slot 0, or when a sampler names it.</item>
    /// </list>
    /// It also writes a vertex shader's <c>POSITION</c> output as <c>SV_Position</c>, which DirectX 11's compiler does by
    /// itself and DXC does not: without it nothing is placed on screen.
    /// Resources share a slot when no entry point uses both, which keeps large files within the 16 slots.
    /// Samples must be written <c>Texture.Sample(Sampler, ...)</c> with the two names themselves.
    /// </summary>
    public static class ShaderRegisters
    {
        private const int Slots = 16;

        private const string TexturePattern =
            @"\b(?:Texture(?:1D|2D|3D|Cube)(?:Array|MS)?|texture(?:2D|3D|CUBE)?)(?:\s*<[^<>;]*>)?\s+(?<name>\w+)\s*(?::\s*register\s*\(\s*\w+\s*\)\s*)?;";

        private sealed class Resource
        {
            public string Name;
            public char Kind;                 // 't' texture or 's' sampler
            public int InsertAt;              // after the name, where ": register(..)" goes
            public int Slot = -1;
            public Resource Partner;          // the sampler of a texture, the texture of a sampler
            public readonly HashSet<string> Entries = new HashSet<string>();
        }

        /// <summary>The whole shader as one source, includes in place, with registers added.</summary>
        /// <param name="included">Receives the included files, for the content build's dependencies.</param>
        /// <param name="samplerForLoads">DirectX 12: MonoGame's compiler refuses a texture without a sampler.</param>
        public static string Assign(string shaderFile, ICollection<string> included, bool samplerForLoads)
        {
            var source = new StringBuilder();
            Expand(Path.GetFullPath(shaderFile), source, new HashSet<string>(StringComparer.OrdinalIgnoreCase), included);
            var pairs = new List<(string Texture, string Sampler)>();
            string text = Precise(ScreenPosition(source.ToString()));
            if (samplerForLoads) text = SampleInsteadOfLoadNever(text);
            text = Pair(text, pairs);
            string code = Blank(text);

            var resources = new List<Resource>();
            var bodies = new Dictionary<string, StringBuilder>(); // functions and macros
            StringBuilder Body(string name) => bodies.TryGetValue(name, out var b) ? b : bodies[name] = new StringBuilder();

            foreach (Match define in Regex.Matches(code, @"^[ \t]*#[ \t]*define[ \t]+(\w+)((?:.*\\\r?\n)*.*)", RegexOptions.Multiline))
                Body(define.Groups[1].Value).AppendLine(define.Groups[2].Value);
            // Preprocessor lines would otherwise look like parts of declarations.
            string flat = Regex.Replace(code, @"^[ \t]*#(?:.*\\\r?\n)*.*", m => Regex.Replace(m.Value, @"[^\r\n]", " "), RegexOptions.Multiline);

            int start = 0;
            for (int i = 0; i < flat.Length; i++)
            {
                if (flat[i] != ';' && flat[i] != '{') continue;
                string head = flat.Substring(start, i - start);
                Match resource = Regex.Match(head,
                    @"^\s*(?:(?<t>Texture(?:1D|2D|3D|Cube)(?:Array|MS)?|texture(?:2D|3D|CUBE)?)(?:\s*<[^>]*>)?|(?<s>SamplerState|SamplerComparisonState|sampler(?:2D|3D|CUBE)?))\s+(?<name>\w+)\s*(?<register>:\s*register\s*\(\s*[ts](?<slot>\d+)\s*\))?");
                if (resource.Success)
                    resources.Add(new Resource
                    {
                        Name = resource.Groups["name"].Value,
                        Kind = resource.Groups["t"].Success ? 't' : 's',
                        InsertAt = start + resource.Groups["name"].Index + resource.Groups["name"].Length,
                        Slot = resource.Groups["register"].Success ? int.Parse(resource.Groups["slot"].Value) : -1,
                    });

                if (flat[i] == '{')
                {
                    if (Regex.IsMatch(head, @"^\s*[ct]buffer\b")) { start = i + 1; continue; }
                    int depth = 0, end = i;
                    for (; end < flat.Length; end++)
                        if (flat[end] == '{') depth++;
                        else if (flat[end] == '}' && --depth == 0) break;
                    Match function = Regex.Match(head, @"(\w+)\s*\(");
                    if (function.Success && !resource.Success)
                        Body(function.Groups[1].Value).Append(head).AppendLine(flat.Substring(i, Math.Min(end + 1, flat.Length) - i));
                    i = end;
                }
                start = i + 1;
            }

            // Which entry points reach each resource.
            var entries = Regex.Matches(code, @"\bcompile\s+\w+\s+(\w+)\s*\(").Select(m => m.Groups[1].Value).Distinct().ToList();
            foreach (string entry in entries)
            {
                var seen = new HashSet<string> { entry };
                var queue = new Queue<string>(seen);
                while (queue.Count > 0)
                {
                    if (!bodies.TryGetValue(queue.Dequeue(), out StringBuilder body)) continue;
                    foreach (Match word in Regex.Matches(body.ToString(), @"\b[A-Za-z_]\w*\b"))
                        if (seen.Add(word.Value)) queue.Enqueue(word.Value);
                }
                foreach (Resource r in resources)
                    if (seen.Contains(r.Name)) r.Entries.Add(entry);
            }

            Resource Find(string name, char kind) => resources.FirstOrDefault(r => r.Name == name && r.Kind == kind);
            foreach (var (texture, sampler) in pairs)
            {
                Resource t = Find(texture, 't'), m = Find(sampler, 's');
                if (t == null || m == null) continue;
                t.Partner = m;
                m.Partner = t;
            }

            var insertions = new List<(int At, string Text)>();
            // Sampled textures first, so one of them takes slot 0.
            foreach (Resource r in resources.Where(r => r.Kind == 't').OrderBy(r => r.Partner == null))
            {
                Resource sampler = r.Partner;
                if (r.Entries.Count == 0) continue; // compiled out
                int slot = r.Slot >= 0 ? r.Slot : sampler?.Slot ?? -1;
                if (slot < 0)
                {
                    var taken = resources.Where(o => o != r && o != sampler && o.Slot >= 0 && o.Entries.Overlaps(r.Entries))
                        .Select(o => o.Slot).ToHashSet();
                    // Slot 0 only for a texture that every entry point reading it also samples.
                    slot = sampler == null || !r.Entries.IsSubsetOf(sampler.Entries) ? 1 : 0;
                    while (taken.Contains(slot)) slot++;
                    if (slot >= Slots)
                        throw new InvalidDataException($"{shaderFile}(1,1): error : more than {Slots} textures " +
                            $"in one shader; '{r.Name}' has no slot left.");
                }
                if (r.Slot < 0) insertions.Add((r.InsertAt, $" : register(t{slot})"));
                if (sampler != null && sampler.Slot < 0) insertions.Add((sampler.InsertAt, $" : register(s{slot})"));
                r.Slot = slot;
                if (sampler != null) sampler.Slot = slot;
            }

            var result = new StringBuilder(text);
            foreach (var (at, add) in insertions.OrderByDescending(x => x.At)) result.Insert(at, add);
            return result.ToString();
        }

        // Same length as the text, so positions match: comments and strings (the #line paths) blanked.
        private static string Blank(string text) => Regex.Replace(text, @"//[^\n]*|/\*.*?\*/|""[^""\n]*""",
            m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);

        // DXC reorders floating-point maths unless told not to, which DirectX 11's compiler does not: noise cells stop
        // lining up and guards against invalid values stop working. "precise" on an entry function's result applies to
        // everything that result is computed from. Pixel shaders only: MonoGame cannot read a precise vertex shader. MonoGame gives no way to pass DXC's own switch for this (/Gis).
        private static string Precise(string text)
        {
            string code = Blank(text);
            var at = new HashSet<int>();
            foreach (string entry in Regex.Matches(code, @"\bcompile\s+PS\w*\s+(\w+)\s*\(").Select(m => m.Groups[1].Value).Distinct())
            foreach (Match function in Regex.Matches(code, @"^[ \t]*(\w+)\s+" + entry + @"\s*\(", RegexOptions.Multiline))
                at.Add(function.Groups[1].Index);

            var result = new StringBuilder(text);
            foreach (int index in at.OrderByDescending(i => i))
                result.Insert(index, "precise ");
            return result.ToString();
        }

        private static string ScreenPosition(string text)
        {
            string code = Blank(text);
            const string position = @":\s*(POSITION0?)\b";
            var outputs = new HashSet<string>();
            var inputs = new HashSet<string>();
            var found = new List<Group>();
            foreach (string entry in Regex.Matches(code, @"\bcompile\s+VS\w*\s+(\w+)\s*\(").Select(m => m.Groups[1].Value).Distinct())
            foreach (Match function in Regex.Matches(code, @"^\s*(\w+)\s+" + entry + @"\s*\(([^)]*)\)(\s*" + position + ")?", RegexOptions.Multiline))
            {
                outputs.Add(function.Groups[1].Value);
                foreach (Match parameter in Regex.Matches(function.Groups[2].Value, @"\b(\w+)\s+\w+"))
                    inputs.Add(parameter.Groups[1].Value);
                if (function.Groups[4].Success) found.Add(function.Groups[4]); // float4 F(..) : POSITION
            }

            var edits = found.Select(g => (At: g.Index, g.Length)).ToList();
            foreach (Match type in Regex.Matches(code, @"\bstruct\s+(\w+)\s*\{[^}]*\}"))
            {
                if (!outputs.Contains(type.Groups[1].Value) || inputs.Contains(type.Groups[1].Value)) continue;
                foreach (Match semantic in Regex.Matches(type.Value, position))
                    edits.Add((type.Index + semantic.Groups[1].Index, semantic.Groups[1].Length));
            }

            var result = new StringBuilder(text);
            foreach (var (at, length) in edits.Distinct().OrderByDescending(e => e.At))
                result.Remove(at, length).Insert(at, "SV_POSITION");
            return result.ToString();
        }

        /// <summary>
        /// Puts every <c>Texture.Load</c> beside a sample of the same texture that never runs, so the compiled shader
        /// has a sampler for it. The condition is a parameter nobody sets, which the compiler cannot remove.
        /// </summary>
        private static string SampleInsteadOfLoadNever(string text)
        {
            string code = Blank(text);
            var textures = Regex.Matches(code, TexturePattern).DistinctBy(m => m.Groups["name"].Value)
                .ToDictionary(m => m.Groups["name"].Value);
            var edits = new List<(int At, int Length, string Text)>();
            var added = new HashSet<string>();
            foreach (Match load in Regex.Matches(code, @"\b(?<t>\w+)\s*\.\s*Load\s*\("))
            {
                string texture = load.Groups["t"].Value;
                if (!textures.TryGetValue(texture, out Match declaration)) continue;
                int end = load.Index + load.Length;
                for (int depth = 1; end < code.Length && depth > 0; end++)
                    depth += code[end] == '(' ? 1 : code[end] == ')' ? -1 : 0;

                Match sample = Regex.Match(code, @"\b" + texture + @"\s*\.\s*(?:Sample\w*|Gather\w*)\s*\(\s*(\w+)");
                string sampler = sample.Success ? sample.Groups[1].Value : "ObsidianLoad__" + texture;
                if (!sample.Success && added.Add(texture))
                    edits.Add((declaration.Index + declaration.Length, 0, $" SamplerState {sampler};"));
                edits.Add((load.Index, 0, $"(ObsidianNever > 0 ? {texture}.SampleLevel({sampler}, 0, 0) : "));
                edits.Add((end, 0, ")"));
            }
            if (edits.Count == 0) return text;

            var result = new StringBuilder(text);
            foreach (var (at, length, replacement) in edits.OrderByDescending(e => e.At))
                result.Remove(at, length).Insert(at, replacement);
            return "float ObsidianNever;\n" + result;
        }

        /// <summary>Gives every sampled texture a sampler of its own, keeping the line count.</summary>
        private static string Pair(string text, List<(string Texture, string Sampler)> pairs)
        {
            // "Texture = <X>" in a sampler makes MonoGame drop X when it is only Loaded.
            foreach (Match binding in Regex.Matches(Blank(text), @"\btexture\s*=\s*[<(]\s*\w+\s*[>)]\s*;", RegexOptions.IgnoreCase).Reverse())
                text = text.Remove(binding.Index, binding.Length);

            string code = Blank(text);
            var samplers = Regex.Matches(code,
                    @"\b(?:SamplerState|SamplerComparisonState|sampler(?:2D|3D|CUBE)?)\s+(?<name>\w+)\s*(?::\s*register\s*\(\s*\w+\s*\)\s*)?(?:=\s*sampler_state\s*)?(?:\{[^}]*\}\s*)?;")
                .DistinctBy(m => m.Groups["name"].Value).ToDictionary(m => m.Groups["name"].Value);
            var textures = Regex.Matches(code, TexturePattern)
                .DistinctBy(m => m.Groups["name"].Value).ToDictionary(m => m.Groups["name"].Value);

            var calls = Regex.Matches(code, @"\b(?<t>\w+)\s*\.\s*(?:Sample\w*|Gather\w*)\s*\(\s*(?<s>\w+)\b")
                .Where(m => textures.ContainsKey(m.Groups["t"].Value) && samplers.ContainsKey(m.Groups["s"].Value)).ToList();
            var used = calls.Select(m => (Texture: m.Groups["t"].Value, Sampler: m.Groups["s"].Value)).Distinct().ToList();

            // The first sampler of a texture keeps the texture's name, so the engine's parameter keeps it too.
            string TextureOf((string Texture, string Sampler) pair) =>
                used.First(u => u.Texture == pair.Texture) == pair ? pair.Texture : $"{pair.Sampler}__{pair.Texture}";
            string SamplerOf((string Texture, string Sampler) pair) =>
                used.Count(u => u.Sampler == pair.Sampler) == 1 ? pair.Sampler : $"{pair.Sampler}__{TextureOf(pair)}";
            pairs.AddRange(used.Select(u => (TextureOf(u), SamplerOf(u))));

            var edits = new List<(int At, int Length, string Text)>();
            foreach (Match call in calls)
            {
                var pair = (call.Groups["t"].Value, call.Groups["s"].Value);
                edits.Add((call.Groups["t"].Index, call.Groups["t"].Length, TextureOf(pair)));
                edits.Add((call.Groups["s"].Index, call.Groups["s"].Length, SamplerOf(pair)));
            }

            // A declaration on one line, under another name.
            string Copy(Match declaration, string name)
            {
                Group old = declaration.Groups["name"];
                string line = text.Substring(declaration.Index, old.Index - declaration.Index) + name +
                    text.Substring(old.Index + old.Length, declaration.Index + declaration.Length - old.Index - old.Length);
                return Regex.Replace(Regex.Replace(line, @"//[^\n]*", ""), @"\s*\n\s*", " ");
            }

            foreach (var group in used.GroupBy(u => u.Sampler))
            {
                Match declaration = samplers[group.Key];
                if (group.Count() == 1) continue;
                string lines = new string('\n', declaration.Value.Count(c => c == '\n'));
                edits.Add((declaration.Index, declaration.Length,
                    string.Join(" ", group.Select(u => Copy(declaration, SamplerOf(u)))) + lines));
            }
            foreach (var group in used.GroupBy(u => u.Texture))
            {
                Match declaration = textures[group.Key];
                if (group.Count() > 1)
                    edits.Add((declaration.Index + declaration.Length, 0,
                        " " + string.Join(" ", group.Skip(1).Select(u => Copy(declaration, TextureOf(u))))));
            }

            var result = new StringBuilder(text);
            foreach (var (at, length, replacement) in edits.OrderByDescending(e => e.At))
                result.Remove(at, length).Insert(at, replacement);
            return result.ToString();
        }

        // #line keeps the compiler's messages pointing at the real files.
        private static void Expand(string file, StringBuilder into, HashSet<string> open, ICollection<string> included)
        {
            string quoted = file.Replace('\\', '/');
            into.Append("#line 1 \"").Append(quoted).Append("\"\n");
            string[] lines = File.ReadAllText(file).Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                Match include = Regex.Match(lines[i], "^\\s*#\\s*include\\s+\"([^\"]+)\"");
                if (!include.Success) { into.Append(lines[i]).Append('\n'); continue; }
                string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), include.Groups[1].Value));
                if (open.Add(path)) // our includes are guarded or included once
                {
                    included.Add(path);
                    Expand(path, into, open, included);
                }
                into.Append("#line ").Append(i + 2).Append(" \"").Append(quoted).Append("\"\n");
            }
        }
    }
}
