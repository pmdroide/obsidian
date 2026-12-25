using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Vista.Editing;

namespace Anvil.Services;

/// <summary>What the UI Editor remembers about a document that is not part of it.</summary>
public sealed class UiEditorState
{
    public List<string> Recent { get; set; } = new();
    public Dictionary<string, List<string>> Hidden { get; set; } = new();
    public Dictionary<string, List<string>> Locked { get; set; } = new();
}

/// <summary>
/// The Vista documents under <c>Content/UI</c>: listing, opening (kept open, so undo survives switching), creating
/// from a template, and the editor's own state in <c>%LOCALAPPDATA%/Anvil/UiEditor</c>.
/// </summary>
public sealed class UiDocumentStore
{
    public static readonly string[] Templates = { "Empty", "HUD", "Menu" };

    private readonly Dictionary<string, UIDocument> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _stateFile;

    public string ContentRoot { get; }
    public string Folder => Path.Combine(ContentRoot, "UI");
    public UiEditorState State { get; private set; } = new();
    public IEnumerable<UIDocument> Open => _open.Values;

    public UiDocumentStore(string contentRoot, string? stateFolder = null)
    {
        ContentRoot = contentRoot;
        stateFolder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Anvil", "UiEditor");
        _stateFile = Path.Combine(stateFolder, "state.json");
        try
        {
            if (File.Exists(_stateFile)) State = JsonSerializer.Deserialize<UiEditorState>(File.ReadAllText(_stateFile)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }

    public void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_stateFile)!);
            File.WriteAllText(_stateFile, JsonSerializer.Serialize(State));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Paths of the XML files that have their stylesheet, relative to the content root, without extension.</summary>
    public IReadOnlyList<string> List() => !Directory.Exists(Folder) ? Array.Empty<string>()
        : Directory.EnumerateFiles(Folder, "*.xml", SearchOption.AllDirectories)
            .Where(x => File.Exists(Path.ChangeExtension(x, ".css")))
            .Select(Key).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    public string Key(string path) => Path.ChangeExtension(Path.GetRelativePath(ContentRoot, path), null).Replace('\\', '/');

    public string XmlPath(string key) => Path.Combine(ContentRoot, key + ".xml");
    public string CssPath(string key) => Path.Combine(ContentRoot, key + ".css");

    public UIDocument Get(string key)
    {
        if (!_open.TryGetValue(key, out UIDocument? document))
        {
            document = UIDocument.Open(XmlPath(key), CssPath(key), "You");
            document.RecoveryDirectory = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(_stateFile))!, "Recovery");
            _open[key] = document;
        }
        State.Recent.Remove(key);
        State.Recent.Insert(0, key);
        if (State.Recent.Count > 8) State.Recent.RemoveAt(State.Recent.Count - 1);
        SaveState();
        return document;
    }

    public void Close(string key)
    {
        if (_open.Remove(key, out UIDocument? document)) document.Dispose();
    }

    /// <summary>Makes the missing file of a pair, empty.</summary>
    public void CreateMissing(string key)
    {
        if (!File.Exists(XmlPath(key))) File.WriteAllText(XmlPath(key), "<div id=\"root\">\n</div>\n");
        if (!File.Exists(CssPath(key))) File.WriteAllText(CssPath(key), "#root {\n    width: 100%;\n    height: 100%;\n}\n");
    }

    public string Create(string name, string template)
    {
        name = name.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("Give the document a file name.");
        string key = "UI/" + name;
        if (File.Exists(XmlPath(key)) || File.Exists(CssPath(key))) throw new InvalidOperationException(name + " already exists.");
        const string root = "#root {\n    width: 100%;\n    height: 100%;\n    color: #F1ECE4;\n    font-family: body;\n}\n";
        var (xml, css) = template switch
        {
            "HUD" => ("<div id=\"root\">\n  <div id=\"health\">\n    <div id=\"health-fill\"></div>\n  </div>\n  <div id=\"score\">0</div>\n</div>\n",
                root + "\n#health {\n    left: 40px;\n    bottom: 40px;\n    width: 320px;\n    height: 18px;\n    background-color: #00000080;\n}\n\n" +
                "#health-fill {\n    width: 100%;\n    height: 100%;\n    background-color: #D9CFC0;\n}\n\n" +
                "#score {\n    right: 40px;\n    top: 32px;\n    width: 240px;\n    height: 48px;\n    text-align: right;\n    font-family: heading;\n}\n"),
            "Menu" => ("<div id=\"root\">\n  <div id=\"title\">Title</div>\n  <div class=\"option\" data-focus=\"\">Play</div>\n  <div class=\"option\" data-focus=\"\">Quit</div>\n</div>\n",
                root + "\n#title {\n    left: 150px;\n    top: 180px;\n    width: 900px;\n    height: 100px;\n    font-family: display;\n}\n\n" +
                ".option {\n    left: 150px;\n    width: 420px;\n    height: 64px;\n    vertical-align: middle;\n}\n\n" +
                ".option:nth-child(2) { top: 340px; }\n.option:nth-child(3) { top: 420px; }\n.option:hover { background-color: #ffffff20; }\n"),
            _ => ("<div id=\"root\">\n</div>\n", root),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(XmlPath(key))!);
        File.WriteAllText(XmlPath(key), xml);
        File.WriteAllText(CssPath(key), css);
        return key;
    }
}
