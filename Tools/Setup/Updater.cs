using System.Diagnostics;

namespace Obsidian.Setup;

/// <summary>
/// --update: moves an installed checkout and its editor to the latest release. Anvil downloads the new release's setup
/// and starts it with this, then closes, because a running editor can't replace itself.
/// </summary>
public static class Updater
{
    public static void Run(Checkout checkout, SetupOptions options, Prompt prompt, Action<Checkout> installFmod)
    {
        if (!checkout.Exists) throw new SetupException($"{checkout.Root} is not an Obsidian checkout.");
        if (options.WaitPid is int pid) WaitFor(pid, prompt);
        if (checkout.EditorIsRunning()) throw new SetupException("Anvil is running from this folder. Close it and update again.");
        Release release = Release.FindLatest() ?? throw new SetupException("There is no release to update to.");

        string temp = Path.Combine(checkout.Root, "Builds", ".setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            // Downloaded first: a failed download must leave the source and the editor as they were.
            prompt.Step($"Downloading {release.Tag}");
            string zip = release.Download(temp, prompt);
            prompt.Step("Engine source");
            checkout.SwitchTo(release.Tag);
            checkout.PrepareContentTools();
            prompt.Step("Anvil editor");
            checkout.Unpack(zip, temp, prompt);
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { prompt.Say($"You can delete {temp}."); } }

        installFmod(checkout);
        prompt.Say($"\nUpdated to {release.Tag}. Starting Anvil.");
        Process.Start(new ProcessStartInfo(checkout.EditorExe) { UseShellExecute = true, WorkingDirectory = checkout.EditorFolder })?.Dispose();
    }

    private static void WaitFor(int pid, Prompt prompt)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            prompt.Say("Waiting for Anvil to close...");
            if (!process.WaitForExit(TimeSpan.FromMinutes(2))) throw new SetupException("Anvil did not close. Close it and update again.");
        }
        catch (ArgumentException) { } // already closed
    }
}
