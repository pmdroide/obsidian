using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Anvil.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Engine.Editor;
using Vista.Editing;
using Point = Microsoft.Xna.Framework.Point;

namespace Anvil.ViewModels;

/// <summary>One element in the UI Editor's tree.</summary>
public sealed partial class UiNode : ObservableObject
{
    public int Index { get; init; }
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Hint { get; init; } = "";
    public ObservableCollection<UiNode> Children { get; } = new();
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _isHidden;
    [ObservableProperty] private bool _isLocked;
    [ObservableProperty] private bool _isShown = true;
}

/// <summary>The UI Editor: one Vista document, its selection, and the edits the canvas, tree and inspector make.</summary>
public partial class UiEditorViewModel : ViewModelBase
{
    private const string Author = "You";
    private static (string Snippet, string Css)? _clipboard;

    private bool _visible, _reading;
    private int _layoutRevision = -1;

    public IEditorBridge? Bridge { get; private set; }
    public UiDocumentStore? Store { get; private set; }
    public UIDocument? Document { get; private set; }
    public string DocumentKey { get; private set; } = "";
    public UIXmlSource? Source { get; private set; }
    private UICascade? _cascade;
    public UICascade? Cascade => _cascade ??= Document == null ? null : new UICascade(Document.Xml, Document.Css);

    public List<int> Selected { get; } = new();
    public event Action? SelectionChanged;
    public event Action? TreeChanged;

    public ObservableCollection<UiNode> Nodes { get; } = new();
    public ObservableCollection<string> Documents { get; } = new();
    public ObservableCollection<string> Recent { get; } = new();
    public ObservableCollection<string> Issues { get; } = new();
    public ObservableCollection<string> History { get; } = new();
    public string[] Templates => UiDocumentStore.Templates;

    [ObservableProperty] private bool _hasDocument;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _hasSingle;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _hasConflict;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _template = "Empty";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _xmlText = "";
    [ObservableProperty] private string _cssText = "";

    // Preview
    public string[] Sizes { get; } = { "1920 x 1080", "2560 x 1080", "1280 x 720", "1024 x 768", "Custom" };
    public string[] Backdrops { get; } = { "Dark", "Light", "Checker", "Scene still" };
    [ObservableProperty] private int _sizeIndex;
    [ObservableProperty] private int _customWidth = 1600;
    [ObservableProperty] private int _customHeight = 900;
    [ObservableProperty] private bool _isCustomSize;
    [ObservableProperty] private int _backdropIndex;
    [ObservableProperty] private bool _playing;
    [ObservableProperty] private bool _grid;
    [ObservableProperty] private bool _hover;
    [ObservableProperty] private bool _pressed;
    [ObservableProperty] private bool _focused;

    // Inspector
    [ObservableProperty] private string _selectionName = "";
    [ObservableProperty] private string _x = "";
    [ObservableProperty] private string _y = "";
    [ObservableProperty] private string _width = "";
    [ObservableProperty] private string _height = "";
    [ObservableProperty] private string _elementText = "";
    [ObservableProperty] private string _elementId = "";
    [ObservableProperty] private string _elementClasses = "";
    [ObservableProperty] private bool _onlyThis;
    [ObservableProperty] private string _affects = "";
    [ObservableProperty] private string _anchorText = "";
    /// <summary>The name of an element that covers the whole screen and hides the rest, or empty.</summary>
    [ObservableProperty] private string _cover = "";
    private int _coverElement = -1;

    public UiPreviewLayout Layout => Bridge?.GetUiPreviewLayout() ?? UiPreviewLayout.Empty;

    public void AttachBridge(IEditorBridge bridge, UiDocumentStore? store = null)
    {
        Bridge = bridge;
        Store = store ?? new UiDocumentStore(bridge.ContentSourceRoot);
        Refresh();
        if (_visible) SetVisible(true);
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        Bridge?.SetUiPreviewVisible(visible);
        if (!visible) return;
        Refresh();
        Push();
    }

    public void Refresh()
    {
        if (Store == null) return;
        Sync(Documents, Store.List());
        Sync(Recent, Store.State.Recent.Where(r => File.Exists(Store.XmlPath(r))).ToList());
    }

    private static void Sync(ObservableCollection<string> into, IReadOnlyList<string> items)
    {
        if (into.SequenceEqual(items)) return;
        into.Clear();
        foreach (string item in items) into.Add(item);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  DOCUMENTS
    ////////////////////////////////////////////////////////////////////////////////

    public void Open(string key)
    {
        if (Store == null) return;
        try
        {
            UIDocument document = Store.Get(key);
            if (Document != null) Document.Changed -= OnDocumentChanged;
            Document = document;
            DocumentKey = key;
            document.Changed += OnDocumentChanged;
            HasDocument = true;
            HasConflict = false;
            Selected.Clear();
            Status = "";
            Reload();
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = ex.Message; }
    }

    [RelayCommand]
    private void OpenDocument(string? key)
    {
        if (key != null) Open(key);
    }

    [RelayCommand]
    private void ShowStart()
    {
        if (Document != null) Document.Changed -= OnDocumentChanged;
        Document = null;
        DocumentKey = "";
        Source = null;
        _cascade = null;
        HasDocument = false;
        Selected.Clear();
        Nodes.Clear();
        Refresh();
        OnSelection();
    }

    [RelayCommand]
    private void Create()
    {
        try { Open(Store!.Create(NewName, Template)); NewName = ""; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { Status = ex.Message; }
    }

    public IEnumerable<string> Unsaved => Store?.Open.Where(d => d.IsDirty).Select(d => Store.Key(d.XmlPath)) ?? Enumerable.Empty<string>();

    public bool SaveAll()
    {
        bool ok = true;
        foreach (UIDocument document in Store?.Open.Where(d => d.IsDirty).ToList() ?? new List<UIDocument>())
        {
            UIApplyResult result = document.Save();
            if (!result.Ok) Status = result.Error ?? "not saved";
            ok &= result.Ok;
        }
        UpdateTitle();
        return ok;
    }

    /// <summary>Forgets unsaved edits (the files stay as they are).</summary>
    public void DiscardAll()
    {
        var dirty = Unsaved.ToList();
        bool current = dirty.Contains(DocumentKey);
        foreach (string key in dirty) Store!.Close(key);
        if (current) ShowStart();
    }

    [RelayCommand]
    private void Save()
    {
        if (Document == null) return;
        UIApplyResult result = Document.Save();
        HasConflict = result.Code == UIDocument.RevisionConflict;
        Status = result.Ok ? "Saved." : result.Error ?? "";
        UpdateTitle();
    }

    [RelayCommand] private void Undo() => Document?.Undo(Author);
    [RelayCommand] private void Redo() => Document?.Redo(Author);

    public void CheckDisk()
    {
        if (Document != null && Document.CheckDisk() == UIDiskState.Conflict) HasConflict = true;
    }

    [RelayCommand]
    private void KeepMine()
    {
        Document?.KeepMine();
        HasConflict = false;
        Status = "Saving will overwrite the outside change.";
    }

    [RelayCommand]
    private void LoadTheirs()
    {
        Document?.LoadTheirs();
        HasConflict = false;
        UpdateTitle();
    }

    private void OnDocumentChanged(UIDocument document, UIRevision revision) => Reload();

    // Everything shown is rebuilt from the text.
    private void Reload()
    {
        if (Document == null) return;
        var keys = Selected.Select(KeyOf).ToList();
        Source = UISource.Xml(Document.Xml);
        _cascade = null;
        XmlText = Document.Xml;
        CssText = Document.Css;
        Issues.Clear();
        foreach (UIProblem p in Source.Problems.Concat(UISource.Css(Document.Css).Problems)) Issues.Add(p.ToString()!);
        History.Clear();
        foreach (UIRevision r in Document.History.Reverse()) History.Add($"{r.Revision}  {r.At.ToLocalTime():HH:mm:ss}  {r.Label}");
        BuildTree();
        Selected.Clear();
        Selected.AddRange(keys.Select(IndexOf).Where(i => i >= 0));
        UpdateTitle();
        Push();
        OnSelection();
    }

    private void UpdateTitle() => Title = Document == null ? "" : DocumentKey + (Document.IsDirty ? " *" : "");

    ////////////////////////////////////////////////////////////////////////////////
    //  TREE
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>An element's name across edits: its id, else where it sits.</summary>
    private string KeyOf(int index)
    {
        UIXmlElement? e = Source?.Element(index);
        if (e == null) return "";
        if (e.Id is { Length: > 0 } id) return "#" + id;
        var path = new List<int>();
        for (; e.Parent != null; e = e.Parent) path.Add(e.Parent.Children.IndexOf(e));
        path.Reverse();
        return string.Join("/", path);
    }

    private int IndexOf(string key) => Source?.Elements.FirstOrDefault(e => KeyOf(e.Index) == key)?.Index ?? -1;

    private void BuildTree()
    {
        var closed = new HashSet<string>(All().Where(n => !n.IsExpanded).Select(n => n.Key));
        var hidden = Flags(Store!.State.Hidden);
        var locked = Flags(Store!.State.Locked);
        Nodes.Clear();
        foreach (UIXmlElement root in Source!.Roots) Add(Nodes, root);
        ApplySearch();
        TreeChanged?.Invoke();

        void Add(ObservableCollection<UiNode> into, UIXmlElement e)
        {
            if (e.IsWrapper)
            {
                foreach (UIXmlElement child in e.Children) Add(into, child);
                return;
            }
            string key = KeyOf(e.Index);
            var node = new UiNode
            {
                Index = e.Index, Key = key, Name = Label(e), Hint = Words(e),
                IsExpanded = !closed.Contains(key), IsHidden = hidden.Contains(key), IsLocked = locked.Contains(key),
            };
            into.Add(node);
            foreach (UIXmlElement child in e.Children) Add(node.Children, child);
        }
    }

    private static string Label(UIXmlElement e) => e.Id is { Length: > 0 } id ? "#" + id
        : e.Tag + string.Concat(e.Classes.Select(c => "." + c));

    private string Words(UIXmlElement e)
    {
        if (e.Children.Count > 0) return "";
        string text = Regex.Replace(UISource.Decode(e.Content.Of(Source!.Text)), @"\s+", " ").Trim();
        return text.Length > 24 ? text.Substring(0, 23) + "…" : text;
    }

    public IEnumerable<UiNode> All() => Walk(Nodes);
    private static IEnumerable<UiNode> Walk(IEnumerable<UiNode> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Walk(n.Children)));
    public UiNode? Node(int index) => All().FirstOrDefault(n => n.Index == index);

    partial void OnSearchChanged(string value) => ApplySearch();

    private void ApplySearch()
    {
        bool Show(UiNode node)
        {
            bool child = false;
            foreach (UiNode c in node.Children) child |= Show(c);
            node.IsShown = child || Search.Length == 0 || node.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
                           node.Hint.Contains(Search, StringComparison.OrdinalIgnoreCase);
            return node.IsShown;
        }
        foreach (UiNode node in Nodes) Show(node);
    }

    private HashSet<string> Flags(Dictionary<string, List<string>> all) =>
        all.TryGetValue(DocumentKey, out var list) ? new HashSet<string>(list) : new HashSet<string>();

    private void Toggle(Dictionary<string, List<string>> all, string key)
    {
        if (!all.TryGetValue(DocumentKey, out var list)) all[DocumentKey] = list = new List<string>();
        if (!list.Remove(key)) list.Add(key);
        Store!.SaveState();
    }

    [RelayCommand]
    public void ToggleHidden(UiNode? node)
    {
        if (node == null || Store == null) return;
        Toggle(Store.State.Hidden, node.Key);
        node.IsHidden = !node.IsHidden;
        PushOptions();
        FindCover();
    }

    [RelayCommand]
    public void ToggleLocked(UiNode? node)
    {
        if (node == null || Store == null) return;
        Toggle(Store.State.Locked, node.Key);
        node.IsLocked = !node.IsLocked;
        SelectionChanged?.Invoke();
    }

    /// <summary>Hidden or locked, itself or an ancestor: the canvas leaves it alone.</summary>
    public bool IsUntouchable(int index)
    {
        for (UIXmlElement? e = Source?.Element(index); e != null; e = e.Parent)
            if (Node(e.Index) is { } node && (node.IsHidden || node.IsLocked)) return true;
        return false;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PREVIEW
    ////////////////////////////////////////////////////////////////////////////////

    public (int Width, int Height) CanvasSize => SizeIndex switch
    {
        1 => (2560, 1080),
        2 => (1280, 720),
        3 => (1024, 768),
        4 => (Math.Clamp(CustomWidth, 320, 3840), Math.Clamp(CustomHeight, 240, 2160)),
        _ => (1920, 1080),
    };

    public void Push()
    {
        if (Bridge == null || Document == null || !_visible) return;
        PushOptions();
        Bridge.EnqueueUiPreviewDocument(Document.Xml, Document.Css, Path.GetDirectoryName(Document.XmlPath)!, Document.Revision);
    }

    public void PushOptions()
    {
        if (Bridge == null || Document == null) return;
        var (width, height) = CanvasSize;
        var states = new List<UiPreviewState>();
        if (Selected.Count == 1)
        {
            if (Hover) states.Add(new UiPreviewState(Selected[0], "v-hover", true));
            if (Pressed) states.Add(new UiPreviewState(Selected[0], "v-active", true));
            if (Focused) states.Add(new UiPreviewState(Selected[0], "v-focus", true));
        }
        Bridge.SetUiPreviewOptions(new UiPreviewOptions
        {
            Width = width, Height = height, Backdrop = (UiPreviewBackdrop)Math.Max(0, BackdropIndex),
            Motion = Playing ? UiPreviewMotion.Playing : UiPreviewMotion.Settled,
            Hidden = All().Where(n => n.IsHidden).Select(n => n.Index).ToArray(), States = states,
        });
    }

    partial void OnSizeIndexChanged(int value) { IsCustomSize = value == 4; PushOptions(); }
    partial void OnCustomWidthChanged(int value) => PushOptions();
    partial void OnCustomHeightChanged(int value) => PushOptions();
    partial void OnBackdropIndexChanged(int value) => PushOptions();
    partial void OnPlayingChanged(bool value) => PushOptions();
    partial void OnHoverChanged(bool value) => PushOptions();
    partial void OnPressedChanged(bool value) => PushOptions();
    partial void OnFocusedChanged(bool value) => PushOptions();

    [RelayCommand] private void Restart() { Bridge?.RestartUiPreview(); Playing = true; Push(); }

    /// <summary>Called by the canvas when a new picture arrived.</summary>
    public void OnFrame()
    {
        var layout = Layout;
        if (layout.Error != null) Status = "Preview: " + layout.Error;
        if (layout.Revision == _layoutRevision) return;
        _layoutRevision = layout.Revision;
        FindCover();
        ReadInspector();
    }

    // A black fade a script removes would otherwise look like a broken preview.
    private void FindCover()
    {
        _coverElement = -1;
        Cover = "";
        var layout = Layout;
        if (Source == null || layout.Elements.Count == 0) return;
        foreach (UiPreviewElement e in layout.Elements.Reverse())
        {
            UIXmlElement? node = Source.Element(e.Id);
            if (node == null || !e.Visible || node.Children.Count > 0 || node.Content.Of(Source.Text).Trim().Length > 0) continue;
            if (Node(e.Id) is { IsHidden: true }) continue;
            if (e.Size.X * layout.Scale < layout.Width - 2 || e.Size.Y * layout.Scale < layout.Height - 2) continue;
            string? colour = Cascade?.For(e.Id, "background-color").FirstOrDefault()?.Value;
            if (colour == null || !Regex.IsMatch(colour, @"^(#([0-9a-fA-F]{3}){1,2}|var\(.*\))$")) continue;
            if (Cascade!.For(e.Id, "opacity").FirstOrDefault()?.Value == "0") continue;
            _coverElement = e.Id;
            Cover = Label(node);
            return;
        }
    }

    [RelayCommand]
    private void HideCover()
    {
        if (Node(_coverElement) is { IsHidden: false } node) ToggleHidden(node);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  SELECTION AND INSPECTOR
    ////////////////////////////////////////////////////////////////////////////////

    public void Select(IEnumerable<int> elements)
    {
        var list = elements.Distinct().Where(i => Source?.Element(i) is { IsWrapper: false }).ToList();
        if (list.SequenceEqual(Selected)) return;
        Selected.Clear();
        Selected.AddRange(list);
        Hover = Pressed = Focused = false;
        OnSelection();
    }

    private void OnSelection()
    {
        HasSelection = Selected.Count > 0;
        HasSingle = Selected.Count == 1;
        ReadInspector();
        SelectionChanged?.Invoke();
    }

    public UiPreviewElement? Placed(int element) => Layout.Elements.FirstOrDefault(e => e.Id == element);

    private void ReadInspector()
    {
        _reading = true;
        try
        {
            SelectionName = Selected.Count == 0 ? "Nothing selected"
                : Selected.Count > 1 ? Selected.Count + " elements" : Label(Source!.Element(Selected[0])!);
            X = Y = Width = Height = ElementText = ElementId = ElementClasses = Affects = AnchorText = "";
            if (Selected.Count != 1 || Cascade == null) return;
            int id = Selected[0];
            UIXmlElement node = Source!.Element(id)!;
            UICascadeEntry? Of(string property) => Cascade.For(id, property).FirstOrDefault();
            string Declared(string near, string far) => Of(near)?.Value ?? "";
            UICascadeEntry? right = Of("right"), bottom = Of("bottom");
            bool fromRight = Of("left") == null && right != null, fromBottom = Of("top") == null && bottom != null;
            X = Declared(fromRight ? "right" : "left", "");
            Y = Declared(fromBottom ? "bottom" : "top", "");
            Width = Of("width")?.Value ?? "";
            Height = Of("height")?.Value ?? "";
            AnchorText = $"X from the {(fromRight ? "right" : "left")}, Y from the {(fromBottom ? "bottom" : "top")}";
            ElementText = UISource.Decode(node.Content.Of(Source.Text)).Trim();
            if (node.Children.Count > 0) ElementText = "";
            ElementId = node.Id ?? "";
            ElementClasses = node.Value("class") ?? "";
            int most = new[] { "left", "top", "right", "bottom", "width", "height" }
                .Select(p => Of(p)).Where(e => e is { Rule: >= 0 }).Select(e => e!.Matches).DefaultIfEmpty(1).Max();
            if (most > 1) Affects = $"Changes {most} elements";
        }
        finally { _reading = false; }
    }

    /// <summary>Runs edits as one undo step.</summary>
    private bool Apply(string label, params UIEdit[] edits) => Apply(label, (IReadOnlyList<UIEdit>)edits);

    private bool Apply(string label, IReadOnlyList<UIEdit> edits)
    {
        if (Document == null || edits.Count == 0) return false;
        UIApplyResult result = Document.Apply(Document.Revision, edits, Author, label);
        Status = result.Ok ? "" : result.Error ?? "";
        return result.Ok;
    }

    private bool Apply(string label, UIPlan plan)
    {
        bool ok = Apply(label, plan.Edits);
        if (ok)
        {
            var notes = plan.Notes.ToList();
            if (plan.Affects > 1) notes.Add($"Changed {plan.Affects} elements (tick \"Only this one\" to change one).");
            Status = string.Join(" ", notes);
        }
        return ok;
    }

    /// <summary>A position or size typed in the inspector: a number (px), a percentage, any CSS value, or empty.</summary>
    public void SetBox(string field, string text)
    {
        if (_reading || Selected.Count != 1 || Cascade == null) return;
        int id = Selected[0];
        string property = field switch
        {
            "x" => Cascade.For(id, "left").Count == 0 && Cascade.For(id, "right").Count > 0 ? "right" : "left",
            "y" => Cascade.For(id, "top").Count == 0 && Cascade.For(id, "bottom").Count > 0 ? "bottom" : "top",
            _ => field,
        };
        text = text.Trim();
        if (text == (Cascade.For(id, property).FirstOrDefault()?.Value ?? "")) return;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) text += "px";
        Apply("set " + property, UIPlacement.Set(Cascade, id, property, text.Length == 0 ? "auto" : text, OnlyThis));
    }

    public void SetText(string text)
    {
        if (_reading || Selected.Count != 1 || Source!.Element(Selected[0]) is not { Children.Count: 0 } node) return;
        if (text == UISource.Decode(node.Content.Of(Source.Text)).Trim()) return;
        Apply("set text", UIEdits.SetText(node.Index, text));
    }

    public void SetId(string id)
    {
        if (_reading || Selected.Count != 1) return;
        UIXmlElement node = Source!.Element(Selected[0])!;
        id = id.Trim();
        if (id == (node.Id ?? "")) return;
        int index = node.Index;
        bool ok = id.Length == 0 ? Apply("remove id", UIEdits.RemoveAttribute(index, "id"))
            : node.Id is { Length: > 0 } old ? Apply("rename id", UIEdits.RenameId(old, id))
            : Apply("set id", UIEdits.SetAttribute(index, "id", id));
        if (ok) Select(new[] { index });
    }

    public void SetClasses(string classes)
    {
        if (_reading || Selected.Count != 1) return;
        UIXmlElement node = Source!.Element(Selected[0])!;
        classes = classes.Trim();
        if (classes == (node.Value("class") ?? "")) return;
        Apply("set classes", classes.Length == 0 ? UIEdits.RemoveAttribute(node.Index, "class")
            : UIEdits.SetAttribute(node.Index, "class", classes));
    }

    /// <summary>Where the parent's box is, or the whole canvas.</summary>
    public (float X, float Y, float Width, float Height) ParentBox(int element)
    {
        var layout = Layout;
        for (UIXmlElement? p = Source?.Element(element)?.Parent; p != null; p = p.Parent)
            if (Placed(p.Index) is { } box) return (box.Position.X, box.Position.Y, box.Size.X, box.Size.Y);
        return (0, 0, layout.Width / layout.Scale, layout.Height / layout.Scale);
    }

    /// <summary>Moves or resizes elements by how far each edge went, in UI units.</summary>
    public void Move(IReadOnlyList<(int Element, float Left, float Top, float Right, float Bottom)> changes, string label)
    {
        if (Cascade == null) return;
        var moves = new List<UIMove>();
        foreach (var c in changes)
        {
            if (Placed(c.Element) is not { } box) continue;
            var parent = ParentBox(c.Element);
            moves.Add(new UIMove
            {
                Element = c.Element, Left = c.Left, Top = c.Top, Right = c.Right, Bottom = c.Bottom,
                ParentWidth = parent.Width, ParentHeight = parent.Height, Width = box.Size.X, Height = box.Size.Y,
            });
        }
        Apply(label, UIPlacement.Move(Cascade, moves, OnlyThis));
    }

    /// <summary>"0,0" to "2,2": left/centre/right, top/middle/bottom.</summary>
    [RelayCommand]
    private void Anchor(string where)
    {
        if (Selected.Count != 1 || Cascade == null || Placed(Selected[0]) is not { } box) return;
        var parent = ParentBox(Selected[0]);
        int id = Selected[0], h = where[0] - '0', v = where[2] - '0';
        UIPlan plan = UIPlacement.Anchor(Cascade, id, true, (UIAnchor)h, box.Position.X - parent.X, box.Size.X, parent.Width,
            parent.Width, OnlyThis);
        UIPlan vertical = UIPlacement.Anchor(Cascade, id, false, (UIAnchor)v, box.Position.Y - parent.Y, box.Size.Y, parent.Height,
            parent.Width, OnlyThis);
        plan.Edits.AddRange(vertical.Edits);
        plan.Affects = Math.Max(plan.Affects, vertical.Affects);
        Apply("anchor", plan);
    }

    /// <summary>Lines the selected elements up, or spreads them with equal gaps.</summary>
    [RelayCommand]
    private void Align(string how)
    {
        var boxes = Selected.Select(Placed).Where(b => b != null).Select(b => b!).ToList();
        if (boxes.Count < 2) return;
        float left = boxes.Min(b => b.Position.X), top = boxes.Min(b => b.Position.Y);
        float right = boxes.Max(b => b.Position.X + b.Size.X), bottom = boxes.Max(b => b.Position.Y + b.Size.Y);
        var changes = new List<(int, float, float, float, float)>();
        void Shift(UiPreviewElement box, float dx, float dy) => changes.Add((box.Id, dx, dy, dx, dy));
        if (how is "spread-x" or "spread-y")
        {
            bool x = how == "spread-x";
            var order = boxes.OrderBy(b => x ? b.Position.X : b.Position.Y).ToList();
            float space = (x ? right - left : bottom - top) - order.Sum(b => x ? b.Size.X : b.Size.Y);
            float gap = space / (order.Count - 1), at = x ? left : top;
            foreach (var box in order)
            {
                Shift(box, x ? at - box.Position.X : 0, x ? 0 : at - box.Position.Y);
                at += (x ? box.Size.X : box.Size.Y) + gap;
            }
        }
        else
            foreach (var box in boxes)
                Shift(box,
                    how == "left" ? left - box.Position.X : how == "right" ? right - box.Position.X - box.Size.X
                        : how == "center" ? (left + right) / 2 - box.Position.X - box.Size.X / 2 : 0,
                    how == "top" ? top - box.Position.Y : how == "bottom" ? bottom - box.Position.Y - box.Size.Y
                        : how == "middle" ? (top + bottom) / 2 - box.Position.Y - box.Size.Y / 2 : 0);
        Move(changes, "align " + how);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  ADD, COPY, DELETE, MOVE IN THE TREE
    ////////////////////////////////////////////////////////////////////////////////

    // Outermost selected elements, last in the file first, so earlier numbers stay valid.
    private List<int> Roots() => Selected
        .Where(i => !Selected.Any(o => o != i && Contains(o, i))).OrderByDescending(i => i).ToList();

    private bool Contains(int outer, int inner)
    {
        for (UIXmlElement? e = Source?.Element(inner)?.Parent; e != null; e = e.Parent)
            if (e.Index == outer) return true;
        return false;
    }

    [RelayCommand]
    public void Delete()
    {
        var roots = Roots();
        if (roots.Count == 0) return;
        Selected.Clear();
        if (!Apply("delete", roots.Select(UIEdits.RemoveElement).ToArray())) OnSelection();
    }

    [RelayCommand]
    public void Duplicate()
    {
        var roots = Roots();
        if (roots.Count > 0) Apply("duplicate", roots.Select(UIEdits.Duplicate).ToArray());
    }

    [RelayCommand]
    public void Copy()
    {
        if (Selected.Count != 1 || Source == null || Document == null) return;
        UIXmlElement node = Source.Element(Selected[0])!;
        string snippet = node.Span.Of(Source.Text);
        var names = new HashSet<string>();
        void Collect(UIXmlElement e)
        {
            foreach (string c in e.Classes) names.Add("." + c);
            if (e.Id is { Length: > 0 } id) names.Add("#" + id);
            foreach (UIXmlElement child in e.Children) Collect(child);
        }
        Collect(node);
        var rules = UISource.Css(Document.Css).Rules.Where(r => !r.IsAtRule && names.Any(n =>
            Regex.IsMatch(r.Selector, Regex.Escape(n) + @"(?![\w-])")));
        _clipboard = (snippet, string.Join("\n", rules.Select(r => r.Span.Of(Document.Css))));
        Status = "Copied " + Label(node) + ".";
    }

    /// <summary>Into the selected element's parent, after it; brings the rules this document doesn't have.</summary>
    [RelayCommand]
    public void Paste()
    {
        if (_clipboard is not { } clip || Source == null || Document == null) return;
        var edits = new List<UIEdit>();
        var (parent, index) = Place();
        if (parent < 0) return;
        edits.Add(UIEdits.InsertElement(parent, index, clip.Snippet.Replace("\r\n", "\n")));
        var have = new HashSet<string>(UISource.Css(Document.Css).Rules.Select(r => r.Selector));
        UICssSource copied = UISource.Css(clip.Css);
        foreach (UICssRule rule in copied.Rules.Where(r => !have.Contains(r.Selector)))
            edits.Add(UIEdits.AddRule(rule.Selector, rule.Declarations.Select(d => (d.Name, d.Value)).ToList()));
        Apply("paste", edits);
    }

    // After the selection, else at the end of the first element of the document.
    private (int Parent, int Index) Place()
    {
        if (Selected.Count > 0 && Source!.Element(Selected[^1]) is { Parent: { } p } e) return (p.Index, p.Children.IndexOf(e) + 1);
        UIXmlElement? root = Source?.Elements.FirstOrDefault(x => !x.IsWrapper);
        return root == null ? (-1, 0) : (root.Index, root.Children.Count);
    }

    /// <summary>Adds a box or a text inside the selected element (or the root), in the middle of it.</summary>
    [RelayCommand]
    private void Add(string kind)
    {
        if (Source == null) return;
        int parent = Selected.Count == 1 ? Selected[0] : Source.Elements.FirstOrDefault(x => !x.IsWrapper)?.Index ?? -1;
        if (parent < 0) return;
        UIXmlElement node = Source.Element(parent)!;
        int n = 1;
        while (Source.Elements.Any(e => e.Id == kind + n)) n++;
        string id = kind + n;
        bool text = kind == "text";
        var declarations = new List<(string, string)> { ("left", "40px"), ("top", "40px"), ("width", text ? "240px" : "200px"),
            ("height", text ? "40px" : "120px") };
        if (!text) declarations.Add(("background-color", "#ffffff30"));
        if (Apply("add " + kind,
                UIEdits.InsertElement(parent, node.Children.Count, $"<div id=\"{id}\">{(text ? "Text" : "")}</div>"),
                UIEdits.AddRule("#" + id, declarations)))
            Select(new[] { Source!.Elements.First(e => e.Id == id).Index });
    }

    /// <summary>Puts an element inside another (or before/after it), keeping where it is on screen.</summary>
    public void Reparent(int element, int target, int where)
    {
        if (Document == null || Source?.Element(element) is not { } node || Source.Element(target) is not { } drop) return;
        UIXmlElement parent = where == 0 ? drop : drop.Parent!;
        if (parent == null || element == target) return;
        int index = where == 0 ? parent.Children.Count : parent.Children.IndexOf(drop) + (where > 0 ? 1 : 0);

        // Mark it, to find it again after the move.
        const string mark = "data-v-moved";
        UITexts texts = Document.Texts;
        try
        {
            UITexts marked = UIEdits.SetAttribute(element, mark, "")(texts);
            marked = UIEdits.MoveElement(element, parent.Index, index)(marked);
            UIXmlElement moved = UISource.Xml(marked.Xml).Elements.First(e => e.Attribute(mark) != null);
            marked = UIEdits.RemoveAttribute(moved.Index, mark)(marked);
            var edits = new List<UIEdit> { UIEdits.ReplaceText(marked.Xml, marked.Css) };

            var from = ParentBox(element);
            var to = parent == node.Parent ? from : Placed(parent.Index) is { } box
                ? (box.Position.X, box.Position.Y, box.Size.X, box.Size.Y) : from;
            float dx = from.X - to.Item1, dy = from.Y - to.Item2;
            if (Placed(element) is { } placed && (Math.Abs(dx) > 0.05f || Math.Abs(dy) > 0.05f))
                edits.AddRange(UIPlacement.Move(new UICascade(marked.Xml, marked.Css), new[]
                {
                    new UIMove { Element = moved.Index, Left = dx, Top = dy, Right = dx, Bottom = dy, ParentWidth = to.Item3,
                                 ParentHeight = to.Item4, Width = placed.Size.X, Height = placed.Size.Y },
                }, onlyThis: true).Edits);
            Selected.Clear();
            if (Apply("move in tree", edits)) Select(new[] { moved.Index });
        }
        catch (InvalidOperationException ex) { Status = ex.Message; }
    }

    public void Scroll(Point pixel, float wheel) => Bridge?.ScrollUiPreview(pixel, wheel);
}
