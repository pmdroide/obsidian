using System;
using System.Threading.Tasks;
using Anvil.Services;
using Anvil.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Obsidian.Setup;

namespace Anvil.Views;

// Updating the editor: checked at startup and from Help > Check for Updates.
public partial class MainWindow
{
    private bool _checkingUpdate;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _ = CheckForUpdate(asked: false);
    }

    private void CheckForUpdates_Click(object? sender, RoutedEventArgs e) => _ = CheckForUpdate(asked: true);

    /// <summary>At startup only a newer release is worth a word; when asked, every outcome is shown.</summary>
    private async Task CheckForUpdate(bool asked)
    {
        if (_checkingUpdate || DataContext is not MainWindowViewModel vm) return;
        _checkingUpdate = true;
        try
        {
            var (release, checkout) = await Task.Run(() => (EditorUpdate.FindNewer(), EditorUpdate.Installed()));
            if (release == null)
            {
                if (asked) await Ask($"No newer version was found. You have {EditorUpdate.Current.ToString(3)}.", null);
                return;
            }
            string found = $"Obsidian {release.Tag.TrimStart('v')} is available (you have {EditorUpdate.Current.ToString(3)}).";
            vm.LogUpdate(found, false);
            if (checkout == null || release.SetupUrl == null)
            {
                if (asked) await Ask(found + "\nThis editor was built from source: update it with Git and build again.", null);
                return;
            }
            if (!await Ask(found + "\nAnvil closes, updates and starts again. Save your work first: unsaved changes are lost.",
                    "Update and restart")) return;
            vm.LogUpdate("Downloading the update...", false);
            await Task.Run(() => EditorUpdate.Start(release, checkout));
            Close();
        }
        catch (Exception ex) when (ex is SetupException or System.IO.IOException or UnauthorizedAccessException
                                      or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        {
            vm.LogUpdate("The update check failed: " + ex.Message, true);
            if (asked) await Ask(ex.Message, null);
        }
        finally { _checkingUpdate = false; }
    }

    /// <summary>A small dialog. With <paramref name="accept"/> it offers that and "Later"; without, only "OK".</summary>
    private async Task<bool> Ask(string message, string? accept)
    {
        var dialog = new Window
        {
            Title = "Anvil update", Width = 440, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var close = new Button { Content = accept == null ? "OK" : "Later", IsCancel = true };
        close.Click += (_, _) => dialog.Close(false);
        buttons.Children.Add(close);
        if (accept != null)
        {
            var yes = new Button { Content = accept };
            yes.Click += (_, _) => dialog.Close(true);
            buttons.Children.Add(yes);
        }
        dialog.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(20), Spacing = 16,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, buttons },
        };
        return await dialog.ShowDialog<bool>(this);
    }
}
