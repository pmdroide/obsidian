using CommunityToolkit.Mvvm.ComponentModel;

namespace Anvil.Models;

/// <summary>A workspace panel identity and its tab title.</summary>
public sealed partial class WorkspaceTabViewModel : ObservableObject
{
    /// <summary>Someone else changed this panel while it was off screen; shown as a dot.</summary>
    [ObservableProperty] private bool _hasActivity;

    /// <summary>The panel has work that is not saved; shown as "*".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    private bool _unsaved;

    public string Title { get; }
    public string DisplayTitle => Unsaved ? Title + " *" : Title;
    public string Kind { get; }
    public bool IsEngine => Kind == "Engine";

    public WorkspaceTabViewModel(string kind, string title)
    {
        Kind = kind;
        Title = title;
    }
}
