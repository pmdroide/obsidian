using System.Text;
using AngleSharp.Html.Parser;
using AngleSharp;
using AngleSharp.Css;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using Anvil.Services;
using Vista;
using Vista.Editing;

internal static partial class UiEditorChecks
{
    public static void Run()
    {
        string folder = Path.Combine(GameBuilder.RepoRoot, "Engine", "Content", "UI");
        var documents = Directory.GetFiles(folder, "*.xml").Where(x => File.Exists(Path.ChangeExtension(x, ".css"))).ToList();
        Check(documents.Count >= 18, "the UI documents are found");
        var failures = new List<string>();
        foreach (string xml in documents)
        {
            Scan(xml, failures);
            OneValueEdit(xml, failures);
        }
        Check(failures.Count == 0, "every document scans and edits cleanly:\n  " + string.Join("\n  ", failures));
        foreach (string xml in documents) Cascade(xml, failures);
        Check(failures.Count == 0, "the winning declaration matches the engine's cascade:\n  " + string.Join("\n  ", failures));
        Operations();
        BrokenInput();
        Placement();
        MixedLineEndings(folder);
        Files();
        Console.WriteLine($"UI editor document checks passed ({documents.Count} documents).");
    }

    // The scanned ranges cover the files, and the elements are the ones the HTML parser finds.
    private static void Scan(string path, List<string> failures)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        string xml = File.ReadAllText(path), css = File.ReadAllText(Path.ChangeExtension(path, ".css"));
        UIXmlSource source = UISource.Xml(xml);
        if (string.Concat(source.Tokens.Select(t => t.Span.Of(xml))) != xml) failures.Add(name + ": the XML tokens don't join up");
        foreach (UIProblem p in source.Problems) failures.Add(name + ": " + p);

        var parsed = new HtmlParser().ParseDocument(UISource.Preview(source));
        var theirs = parsed.Body!.QuerySelectorAll("*");
        var mine = source.Elements.Where(e => !e.IsWrapper).ToList();
        if (theirs.Length != mine.Count) failures.Add($"{name}: {mine.Count} elements scanned, {theirs.Length} parsed");
        else
            for (int i = 0; i < mine.Count; i++)
            {
                string tag = mine[i].Tag == "image" ? "img" : mine[i].Tag;
                if (theirs[i].LocalName != tag || theirs[i].GetAttribute(UISource.SourceAttribute) != mine[i].Index.ToString() ||
                    theirs[i].Id != mine[i].Id || theirs[i].ClassName != mine[i].Value("class"))
                {
                    failures.Add($"{name}: element {mine[i]} is <{theirs[i].LocalName}> to the parser");
                    break;
                }
            }

        UICssSource styles = UISource.Css(css);
        foreach (UIProblem p in styles.Problems) failures.Add(name + ": " + p);
        Gaps(name, css, styles.Rules, 0, css.Length, failures);
        foreach (UICssRule rule in styles.Rules)
        {
            if (rule.IsAtRule) Gaps(name, css, rule.Frames, rule.Body.Start, rule.Body.End, failures);
            foreach (UICssRule r in rule.IsAtRule ? rule.Frames : new List<UICssRule> { rule })
            {
                int at = r.Body.Start;
                foreach (UICssDeclaration d in r.Declarations)
                {
                    if (!Blank(css.Substring(at, d.Span.Start - at))) failures.Add($"{name}: text lost before {r.Selector} {d.Name}");
                    at = d.Span.End;
                }
                if (!Blank(css.Substring(at, r.Body.End - at))) failures.Add($"{name}: text lost at the end of {r.Selector}");
            }
        }
    }

    // Between rules there is only space and comments.
    private static void Gaps(string name, string css, IReadOnlyList<UICssRule> rules, int from, int to, List<string> failures)
    {
        foreach (UICssRule rule in rules)
        {
            if (!Blank(css.Substring(from, rule.Span.Start - from))) failures.Add($"{name}: text lost before {rule.Selector}");
            from = rule.Span.End;
        }
        if (!Blank(css.Substring(from, to - from))) failures.Add($"{name}: text lost after the last rule");
    }

    private static bool Blank(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Trim(' ', '\t', '\r', '\n', ';').Length == 0;

    // Changing one value changes only that value, and undo gives the same bytes back.
    private static void OneValueEdit(string path, List<string> failures)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        using var document = UIDocument.Open(path, Path.ChangeExtension(path, ".css"));
        UITexts before = document.Texts;
        foreach (UICssRule rule in UISource.Css(before.Css).Rules.Where(r => !r.IsAtRule && r.Declarations.Count > 0))
        {
            UICssDeclaration d = rule.Declarations[0];
            if (rule.Declaration(d.Name) != d) continue;
            if (!document.Apply(UIEdits.SetDeclaration(rule.Index, d.Name, "7px"), "check", "one value").Ok ||
                document.Css != before.Css.Substring(0, d.ValueSpan.Start) + "7px" + before.Css.Substring(d.ValueSpan.End) ||
                document.Xml != before.Xml)
                failures.Add($"{name}: changing {rule.Selector} {d.Name} touched more than the value");
            document.Undo("check");
            if (document.Texts != before) failures.Add(name + ": undo of a declaration");
            break;
        }
        UIXmlElement element = UISource.Xml(before.Xml).Elements.FirstOrDefault(e => e.Attribute("id") != null);
        if (element != null)
        {
            var id = element.Attribute("id");
            document.Apply(UIEdits.SetAttribute(element.Index, "id", "changed"), "check", "id");
            if (document.Xml != before.Xml.Substring(0, id.ValueSpan.Start) + "changed" + before.Xml.Substring(id.ValueSpan.End))
                failures.Add(name + ": changing an id touched more than the value");
            document.Undo("check");
        }
        if (document.Texts != before || document.IsDirty) failures.Add(name + ": not clean after undo");
    }

    // The declaration UICascade names as the winner is the one AngleSharp applies, for the properties the editor writes.
    private static void Cascade(string path, List<string> failures)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        string xml = File.ReadAllText(path), css = File.ReadAllText(Path.ChangeExtension(path, ".css"));
        var cascade = new UICascade(xml, css);
        var context = AngleSharp.BrowsingContext.New(AngleSharp.Configuration.Default.WithCss().WithRenderDevice(
            new AngleSharp.Css.DefaultRenderDevice { ViewPortWidth = 1920, ViewPortHeight = 1080 }));
        var parser = context.GetService<IHtmlParser>()!;
        var document = parser.ParseDocument($"<style>{UICssRewriter.Rewrite(css)}</style>{UISource.Preview(cascade.Xml)}");
        var styles = document.DefaultView!.GetStyleCollection();
        var elements = document.All.Where(e => e.HasAttribute(UISource.SourceAttribute))
            .ToDictionary(e => int.Parse(e.GetAttribute(UISource.SourceAttribute)!));
        // The same value written through the engine's parser, so "#fff" and "rgba(255, 255, 255, 1)" compare equal.
        var probe = parser.ParseDocument("<div></div>").QuerySelector("div")!;
        string Normal(string property, string value)
        {
            probe.SetAttribute("style", property + ": " + value);
            return probe.GetStyle().GetPropertyValue(property);
        }

        int compared = 0;
        foreach (var (index, element) in elements)
        {
            // Lengths come from the cascaded style in the engine (percentages stay); colours from the current one.
            var cascaded = styles.ComputeCascadedStyle(element);
            var current = element.ComputeCurrentStyle();
            foreach (string property in new[] { "left", "top", "width", "height", "color", "background-color", "opacity" })
            {
                var mine = cascade.For(index, property).FirstOrDefault();
                string theirs = property.EndsWith("color") || property == "opacity"
                    ? current.GetPropertyValue(property) : cascaded.GetPropertyValue(property);
                // Variables and shorthands are compared by what they resolve to elsewhere.
                if (mine != null && (!mine.Direct || mine.Value.Contains("var("))) continue;
                if (mine == null)
                {
                    if (theirs.Length > 0 && theirs != "inherit" && property != "color")
                        failures.Add($"{name}: <{element.LocalName} class='{element.ClassName}'> {property} is {theirs}, no declaration found");
                    continue;
                }
                compared++;
                string expected = Normal(property, mine.Value.Replace("!important", "").Trim());
                if (expected.Length > 0 && theirs != expected)
                    failures.Add($"{name}: <{element.LocalName} id='{element.Id}' class='{element.ClassName}'> {property}: " +
                                 $"'{mine.Value}' from {mine.Selector}, the engine has '{theirs}'");
            }
        }
        if (compared == 0) failures.Add(name + ": nothing was compared");
    }

    private static void Operations()
    {
        const string xml = "<body>\r\n  <div id=\"a\" class=\"card big\">\r\n    <div class=\"title\">One &amp; two</div>\r\n  </div>\r\n  <div id=\"b\"></div>\r\n</body>\r\n";
        const string css = ".card { left: 1px; }\r\n#a { top: 2px }\r\n.card:hover .title { color: red; }\r\n";
        var t = new UITexts(xml, css);
        UIXmlSource Read() => UISource.Xml(t.Xml);
        int Index(string id) => Read().Elements.First(e => e.Id == id).Index;
        void Clean(string what) => Check(Read().Problems.Count == 0 && UISource.Css(t.Css).Problems.Count == 0 &&
            !t.Xml.Replace("\r\n", "").Contains('\n') && !t.Css.Replace("\r\n", "").Contains('\n'), what + " leaves clean files:\n" + t.Xml + t.Css);

        t = UIEdits.SetText(2, "3 < 4")(t);
        Check(t.Xml.Contains(">3 &lt; 4</div>"), "text is escaped");
        t = UIEdits.SetAttribute(1, "title", "say \"hi\"")(t);
        Check(t.Xml.Contains("class=\"card big\" title=\"say &quot;hi&quot;\">") && Read().Element(1).Value("title") == "say \"hi\"",
            "a new attribute goes after the last one, escaped");
        t = UIEdits.RemoveAttribute(1, "title")(t);
        Clean("removing an attribute");
        t = UIEdits.InsertElement(Index("b"), 0, "<div class=\"new\">\n  <div class=\"in\"></div>\n</div>")(t);
        Check(t.Xml.Contains("<div id=\"b\">\r\n    <div class=\"new\">\r\n      <div class=\"in\"></div>\r\n    </div>\r\n  </div>"),
            "a first child is indented inside its parent:\n" + t.Xml);
        t = UIEdits.Duplicate(Index("a"))(t);
        Check(Read().Elements.Count(e => e.Classes.Contains("card")) == 2 && Read().Elements.Any(e => e.Id == "a-2"),
            "a copy gets a new id");
        t = UIEdits.RemoveElement(Index("a-2"))(t);
        Clean("duplicating and removing");
        t = UIEdits.MoveElement(Index("a"), Index("b"), 1)(t);
        Check(Read().Elements.First(e => e.Id == "a").Parent.Id == "b" && Read().Elements.First(e => e.Id == "a").Children.Count == 1,
            "an element moves with its children");
        t = UIEdits.Wrap(Index("a"), "div", "class=\"wrap\"")(t);
        Check(Read().Elements.First(e => e.Id == "a").Parent.Classes.SequenceEqual(new[] { "wrap" }), "wrapping");
        Clean("moving and wrapping");
        t = UIEdits.RenameClass("card", "tile")(t);
        t = UIEdits.RenameId("a", "first")(t);
        Check(t.Css.Contains(".tile {") && t.Css.Contains("#first {") && t.Css.Contains(".tile:hover .title") &&
              t.Xml.Contains("class=\"tile big\"") && t.Xml.Contains("id=\"first\""), "renaming changes XML and CSS together");
        t = UIEdits.SetInlineStyle(Index("first"), "left", "4px")(t);
        t = UIEdits.SetInlineStyle(Index("first"), "top", "5px")(t);
        Check(t.Xml.Contains("style=\"left: 4px; top: 5px;\""), "inline declarations");
        t = UIEdits.SetInlineStyle(Index("first"), "left", null)(t);
        t = UIEdits.SetInlineStyle(Index("first"), "top", null)(t);
        Check(!t.Xml.Contains("style="), "an empty style attribute goes away");
        t = UIEdits.SetDeclaration(1, "left", "9px")(t);
        Check(t.Css.Contains("#first { top: 2px; left: 9px; }"), "a new declaration keeps a one-line rule on one line: " + t.Css);
        t = UIEdits.RemoveDeclaration(1, "top")(t);
        t = UIEdits.AddRule(".fresh", new[] { ("width", "1px") })(t);
        Check(t.Css.EndsWith(".fresh { width: 1px; }\r\n"), "a new rule is written like the others: " + t.Css);
        t = UIEdits.RemoveRule(3)(t);
        Clean("style rules");

        var many = new UITexts("", ".a {\n  left: 1px;\n  top: 2px; /* why */\n}\n");
        many = UIEdits.SetDeclaration(0, "width", "3px")(many);
        Check(many.Css == ".a {\n  left: 1px;\n  top: 2px; /* why */\n  width: 3px;\n}\n", "a new line in a multi-line rule:\n" + many.Css);
        many = UIEdits.RemoveDeclaration(0, "width")(many);
        Check(many.Css == ".a {\n  left: 1px;\n  top: 2px; /* why */\n}\n", "removing it again gives the same text:\n" + many.Css);
    }

    // Moving and resizing keeps units and anchors.
    private static void Placement()
    {
        var t = new UITexts(
            "<div id=\"root\"><div id=\"l\" class=\"box\"></div><div id=\"r\"></div><div id=\"c\"></div><div class=\"box\"></div><div id=\"new\"></div></div>",
            ".box { left: 10px; top: 5%; width: 100px; }\n#r { right: 20px; bottom: 30px; }\n#c { left: 50%; margin-left: -200px; width: 400px; top: var(--y); }\n");
        string Apply(int element, float left, float top, float right, float bottom, bool only = false)
        {
            var move = new UIMove { Element = element, Left = left, Top = top, Right = right, Bottom = bottom,
                                    ParentWidth = 1000, ParentHeight = 500, Width = 100, Height = 50 };
            UIPlan plan = UIPlacement.Move(new UICascade(t.Xml, t.Css), new[] { move }, only);
            UITexts result = t;
            foreach (UIEdit edit in plan.Edits) result = edit(result);
            return result.Css + result.Xml + string.Join("|", plan.Notes) + "#" + plan.Affects;
        }
        string moved = Apply(1, 5, 25, 5, 25);
        Check(moved.Contains(".box { left: 15px; top: 10%; width: 100px; }") && moved.EndsWith("#2"),
            "a shared rule changes in its own units and says how many it affects: " + moved);
        Check(Apply(1, 5, 0, 5, 0, only: true).Contains("class=\"box\" style=\"left: 15px;\""), "only this one writes its style");
        moved = Apply(2, 5, 0, 5, 0);
        Check(moved.Contains("#r { right: 15px; bottom: 30px; }") && !moved.Contains("#r { left"), "held from the right stays right: " + moved);
        moved = Apply(3, 10, 7, 10, 7);
        Check(moved.Contains("left: 50%; margin-left: -190px; width: 400px; top: var(--y)") && moved.Contains("formula"),
            "centred elements move their margin, formulas stay: " + moved);
        moved = Apply(1, 0, 0, 50, 0);
        Check(moved.Contains("left: 10px; top: 5%; width: 150px; }"), "resizing from the right changes the width: " + moved);
        moved = Apply(5, 8, 0, 8, 0);
        Check(moved.Contains("#new {") && moved.Contains("left: 8px;"), "an element without rules gets one: " + moved);

        UIPlan anchored = UIPlacement.Anchor(new UICascade(t.Xml, t.Css), 1, true, UIAnchor.End, 10, 100, 1000, 1000, true);
        UITexts after = t;
        foreach (UIEdit edit in anchored.Edits) after = edit(after);
        Check(after.Xml.Contains("style=\"right: 890px; left: auto;\""), "changing the anchor keeps the place: " + after.Xml);
    }

    private static void BrokenInput()
    {
        foreach (string xml in new[] { "<div", "<div a=\"x>", "</p>", "<div><span></div>", "<!-- no end", "<div/><b>", "< <<>>", "" })
        {
            UIXmlSource source = UISource.Xml(xml);
            Check(string.Concat(source.Tokens.Select(t => t.Span.Of(xml))) == xml, "broken XML is still covered: " + xml);
        }
        Check(UISource.Xml("<div/><b></b>").Problems.Any(p => p.Message.Contains("does not close")), "a self-closed div is reported");
        foreach (string css in new[] { "a {", "a { b: \"c; }", "}", "a b;", "/* no end", "a { url( }", "@keyframes x { 0% { a: 1" })
            Check(UISource.Css(css).Problems.Count > 0, "broken CSS is reported: " + css);
        UICssRule rule = UISource.Css("a { background: url(\"x;}.png\"); content: ';'; }").Rules[0];
        Check(rule.Declarations.Count == 2 && rule.Declarations[0].Value == "url(\"x;}.png\")", "quotes and url() hide ';' and '}'");
    }

    private static void MixedLineEndings(string folder)
    {
        string css = File.ReadAllText(Path.Combine(folder, "PunchGame.css"));
        static (int, int) Endings(string s)
        {
            int windows = s.Split("\r\n").Length - 1;
            return (windows, s.Count(c => c == '\n') - windows);
        }
        var (crlf, lf) = Endings(css);
        Check(crlf > 0 && lf > 0, "PunchGame.css still mixes line endings");
        var t = new UITexts("", css);
        foreach (UICssRule rule in UISource.Css(css).Rules.Where(r => !r.IsAtRule).Reverse())
        {
            string changed = UIEdits.SetDeclaration(rule.Index, "z-index", "3")(t).Css;
            var (c, l) = Endings(changed);
            bool windows = UIEdits.NewlineAt(css, rule.Body.Start + 1) == "\r\n";
            Check(c >= crlf && l >= lf && (rule.Body.Of(css).Contains('\n') ? c + l == crlf + lf + 1 && (windows ? c == crlf + 1 : l == lf + 1)
                : c == crlf && l == lf), "a new declaration keeps " + rule.Selector + "'s line endings");
        }
    }

    // Saving, the BOM, outside changes and recovery, on copies.
    private static void Files()
    {
        string folder = Path.Combine(Path.GetTempPath(), "obsidian-ui-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string xml = Path.Combine(folder, "a.xml"), css = Path.Combine(folder, "a.css");
            File.WriteAllText(xml, "<div id=\"a\">é</div>\r\n", new UTF8Encoding(true));
            File.WriteAllText(css, "#a { left: 1px; }\n", new UTF8Encoding(false));
            byte[] original = File.ReadAllBytes(xml);
            using var document = UIDocument.Open(xml, css);
            document.RecoveryDirectory = Path.Combine(folder, "recovery");
            Check(!document.Apply(7, new[] { UIEdits.SetText(0, "x") }, "check", "old").Ok, "an old revision is refused");
            Check(!document.Apply(UIEdits.SetText(9, "x"), "check", "bad").Ok && !document.IsDirty, "a failed edit changes nothing");
            document.Apply(UIEdits.SetText(0, "x"), "check", "text");
            document.WriteRecovery();
            Check(document.IsDirty && File.Exists(Path.Combine(document.RecoveryDirectory, "a.xml.uirecovery")), "a recovery copy");
            Check(document.Save().Ok && !document.IsDirty && File.ReadAllBytes(xml).Take(3).SequenceEqual(original.Take(3)) &&
                  !File.Exists(Path.Combine(document.RecoveryDirectory, "a.xml.uirecovery")), "saving keeps the BOM");
            document.Undo("check");
            document.Save();
            Check(File.ReadAllBytes(xml).SequenceEqual(original), "undo and save give the original bytes");

            File.WriteAllText(css, "#a { left: 2px; }\n");
            Check(document.CheckDisk() == UIDiskState.Reloaded && document.Css.Contains("2px"), "a clean document reloads");
            document.Apply(UIEdits.SetDeclaration(0, "left", "3px"), "check", "mine");
            File.WriteAllText(css, "#a { left: 4px; }\n");
            Check(document.CheckDisk() == UIDiskState.Conflict && !document.Save().Ok && File.ReadAllText(css).Contains("4px"),
                "unsaved edits are never written over an outside change without asking");
            document.LoadTheirs();
            Check(document.Css.Contains("4px") && !document.IsDirty, "load theirs");
            document.Apply(UIEdits.SetDeclaration(0, "left", "5px"), "check", "mine");
            File.WriteAllText(css, "#a { left: 6px; }\n");
            document.KeepMine();
            Check(document.Save().Ok && File.ReadAllText(css).Contains("5px"), "keep mine");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("UI editor check failed: " + message);
    }
}
