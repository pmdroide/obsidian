using System;
using System.ComponentModel;
using System.Linq;
using Anvil.Controls;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Anvil.Views;

public partial class UiEditorView : UserControl
{
    private UiEditorViewModel? _editor;
    private bool _syncing;
    private UiNode? _dragNode;
    private Point _dragStart;

    public UiEditorView()
    {
        InitializeComponent();
        var canvas = this.FindControl<UiCanvas>("Canvas")!;
        canvas.ZoomChanged += () => this.FindControl<TextBlock>("ZoomText")!.Text = $"{canvas.Zoom * 100:0}%";
        this.FindControl<Button>("FitButton")!.Click += (_, _) => canvas.Fit();
        this.FindControl<Button>("ActualButton")!.Click += (_, _) => canvas.ActualSize();

        // Typed values are applied on Enter or when the box is left.
        Commit("XBox", t => _editor?.SetBox("x", t));
        Commit("YBox", t => _editor?.SetBox("y", t));
        Commit("WidthBox", t => _editor?.SetBox("width", t));
        Commit("HeightBox", t => _editor?.SetBox("height", t));
        Commit("TextBox_", t => _editor?.SetText(t));
        Commit("IdBox", t => _editor?.SetId(t));
        Commit("ClassesBox", t => _editor?.SetClasses(t));

        var tree = this.FindControl<TreeView>("Tree")!;
        tree.SelectionChanged += (_, _) =>
        {
            if (_syncing || _editor == null) return;
            _syncing = true;
            var chosen = tree.SelectedItems?.OfType<UiNode>().Select(n => n.Index).ToList() ?? new();
            _editor.Select(chosen);
            if (chosen.Count == 1) _editor.Bridge?.ScrollUiPreviewTo(chosen[0]);
            _syncing = false;
        };
        // Dragging a row onto another moves the element: onto the middle puts it inside, near an edge before or after.
        tree.AddHandler(PointerPressedEvent, (_, e) =>
        {
            _dragNode = (e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(true)?.DataContext as UiNode;
            _dragStart = e.GetPosition(tree);
        }, RoutingStrategies.Tunnel);
        tree.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            var from = _dragNode;
            _dragNode = null;
            Point at = e.GetPosition(tree);
            if (from == null || _editor == null || Math.Abs(at.Y - _dragStart.Y) < 8) return;
            var item = (tree.InputHitTest(at) as Visual)?.FindAncestorOfType<TreeViewItem>(true);
            if (item?.DataContext is not UiNode target || target == from) return;
            // The row itself, not the row with its children under it.
            double y = e.GetPosition(item).Y;
            _editor.Reparent(from.Index, target.Index, y < 7 ? -1 : y > 17 ? 1 : 0);
        }, RoutingStrategies.Tunnel);

        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    private void Commit(string name, Action<string> apply)
    {
        var box = this.FindControl<TextBox>(name)!;
        box.LostFocus += (_, _) => apply(box.Text ?? "");
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            apply(box.Text ?? "");
            e.Handled = true;
        };
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_editor is not { HasDocument: true }) return;
        bool typing = e.Source is TextBox { IsReadOnly: false };
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            switch (e.Key)
            {
                case Key.S: (e.Source as TextBox)?.RaiseEvent(new RoutedEventArgs(LostFocusEvent)); _editor.SaveCommand.Execute(null); break;
                case Key.Z when !typing: _editor.UndoCommand.Execute(null); break;
                case Key.Y when !typing: _editor.RedoCommand.Execute(null); break;
                case Key.D when !typing: _editor.Duplicate(); break;
                case Key.C when !typing && e.Source is not TextBox: _editor.Copy(); break;
                case Key.V when !typing: _editor.Paste(); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && !typing)
        {
            _editor.Delete();
            e.Handled = true;
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor != null)
        {
            _editor.SelectionChanged -= SyncTree;
            _editor.TreeChanged -= SyncTree;
        }
        _editor = DataContext as UiEditorViewModel;
        if (_editor == null) return;
        _editor.SelectionChanged += SyncTree;
        _editor.TreeChanged += SyncTree;
    }

    private void SyncTree()
    {
        var tree = this.FindControl<TreeView>("Tree")!;
        if (_syncing || _editor == null || tree.SelectedItems == null) return;
        _syncing = true;
        tree.SelectedItems.Clear();
        foreach (int index in _editor.Selected)
            if (_editor.Node(index) is { } node) tree.SelectedItems.Add(node);
        _syncing = false;
    }
}
