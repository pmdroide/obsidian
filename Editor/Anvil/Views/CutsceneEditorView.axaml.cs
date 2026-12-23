using Anvil.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Anvil.Views;

/// <summary>
/// The cutscene maker panel, docked in the main window above Console and Assets (<see cref="CutscenesViewModel"/>).
/// Its keyboard shortcuts work while the focus is in the panel (click the timeline): Space play/pause, K add a key,
/// Delete remove the selection, Ctrl+D duplicate, Ctrl+Z / Ctrl+Y undo and redo, Ctrl+S save, Left/Right step the
/// playhead (Shift 1 s, Ctrl to the next key or event), Home/End.
/// </summary>
public partial class CutsceneEditorView : UserControl
{
    public CutsceneEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not CutscenesViewModel vm || !vm.HasCutscene) return;
        // Text boxes and number fields keep their own keys (including their Ctrl+Z).
        for (var control = e.Source as Control; control != null && control != this; control = control.Parent as Control)
            if (control is TextBox or NumericUpDown or ComboBox) return;

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Space when !ctrl: vm.TogglePlayCommand.Execute(null); break;
            case Key.K when !ctrl: vm.AddKeyFromViewCommand.Execute(null); break;
            case Key.Delete: vm.RemoveSelectedCommand.Execute(null); break;
            case Key.D when ctrl: vm.DuplicateCommand.Execute(null); break;
            case Key.Z when ctrl && !shift: vm.UndoCommand.Execute(null); break;
            case Key.Y when ctrl:
            case Key.Z when ctrl: vm.RedoCommand.Execute(null); break;
            case Key.S when ctrl: vm.SaveCommand.Execute(null); break;
            case Key.Left when ctrl: vm.PreviousMarkerCommand.Execute(null); break;
            case Key.Right when ctrl: vm.NextMarkerCommand.Execute(null); break;
            case Key.Left: vm.StepPlayhead(shift ? -1 : -0.1); break;
            case Key.Right: vm.StepPlayhead(shift ? 1 : 0.1); break;
            case Key.Home: vm.Playhead = 0; break;
            case Key.End: vm.Playhead = vm.Duration; break;
            default: return;
        }
        e.Handled = true;
    }
}
