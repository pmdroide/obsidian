using System;
using Anvil.Controls;
using Anvil.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Anvil.Views;

public partial class MapEditorView : UserControl
{
    public MapEditorView()
    {
        InitializeComponent();
        var grid = this.FindControl<ComboBox>("GridBox")!;
        foreach (double size in MapEditorViewModel.GridSizes) grid.Items.Add(size + " m");

        var bar = this.FindControl<WrapPanel>("ToolBar")!;
        foreach (var (id, _, label) in MapEditorViewModel.Tools)
        {
            var button = new Avalonia.Controls.Primitives.ToggleButton
            {
                Content = label, FontSize = 11, Tag = id, Margin = new Avalonia.Thickness(0, 0, 3, 3), Padding = new Avalonia.Thickness(7, 2),
            };
            button.Click += (_, _) =>
            {
                if (Model != null) Model.Tool = id;
                Check();
                this.FindControl<MapPlanCanvas>("Plan")!.Focus();
            };
            bar.Children.Add(button);
        }
        DataContextChanged += (_, _) =>
        {
            if (Model == null) return;
            Model.ToolChanged += Check;
            Check();
        };
    }

    private MapEditorViewModel? Model => DataContext as MapEditorViewModel;

    private void Check()
    {
        foreach (var child in this.FindControl<WrapPanel>("ToolBar")!.Children)
            if (child is Avalonia.Controls.Primitives.ToggleButton button)
                button.IsChecked = (string?)button.Tag == Model?.Tool;
    }

    private void CameraFrame_Click(object? sender, RoutedEventArgs e)
    {
        if (Model == null || sender is not Avalonia.Controls.Primitives.ToggleButton button) return;
        Model.ShowCameraFrame = button.IsChecked == true;
        this.FindControl<MapPlanCanvas>("Plan")!.InvalidateVisual();
    }

    private void Preview_Loaded(object? sender, RoutedEventArgs e)
    {
        if (sender is MapPlanCanvas { DataContext: MapTemplate template } canvas)
        {
            canvas.Preview = template.Preview;
            canvas.InvalidateVisual();
        }
    }

    private void Template_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MapTemplate template) Model?.NewMapCommand.Execute(template);
    }

    private void Property_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: MapPropertyRow row } box) Model?.SetProperty(row.Field, box.Text ?? "");
    }

    private void Property_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Property_LostFocus(sender, e);
        e.Handled = true;
    }

    private void Outline_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MapOutlineRow row) Model?.SelectRowCommand.Execute(row);
    }

    private void Lock_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MapOutlineRow row) Model?.ToggleLockCommand.Execute(row);
    }

    private void Issue_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MapIssueRow row) Model?.GoToCommand.Execute(row);
    }

    private void Fix_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MapIssueRow row) Model?.FixCommand.Execute(row);
    }
}
