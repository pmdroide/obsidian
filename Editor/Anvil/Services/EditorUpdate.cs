using System;
using System.Diagnostics;
using System.IO;
using Obsidian.Setup;

namespace Anvil.Services;

/// <summary>Looks for a newer release on GitHub and hands the update to that release's setup program.</summary>
public static class EditorUpdate
{
    public static Version Current => typeof(EditorUpdate).Assembly.GetName().Version!;

    /// <summary>The latest release when it is newer than this editor, else null. Blocks; throws SetupException offline.</summary>
    public static Release? FindNewer() => Release.FindLatest() is { } release && release.IsNewerThan(Current) ? release : null;

    /// <summary>
    /// The checkout this editor was installed in, or null for an editor built by a developer (run from the project, or in
    /// a checkout on a development branch), which updates through Git.
    /// </summary>
    public static Checkout? Installed()
    {
        if (Checkout.FindAbove(AppContext.BaseDirectory) is not { } root) return null;
        var checkout = new Checkout(root);
        bool installed = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)
            .Equals(checkout.EditorFolder, StringComparison.OrdinalIgnoreCase);
        return installed && checkout.CanSwitchRelease() ? checkout : null;
    }

    /// <summary>Downloads the release's setup and starts it. It waits for this process, so close the editor next.</summary>
    public static void Start(Release release, Checkout checkout)
    {
        string folder = Directory.CreateTempSubdirectory("obsidian-update-").FullName;
        string setup = release.DownloadSetup(folder, new Prompt(TextReader.Null, TextWriter.Null, automatic: true));
        var start = new ProcessStartInfo(setup) { UseShellExecute = true };
        foreach (string argument in new[] { "--update", "--dir", checkout.Root, "--wait-pid", Environment.ProcessId.ToString() })
            start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }
}
