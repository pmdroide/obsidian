using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.IO.Compression;

namespace Obsidian.Setup;

/// <summary>The engine's source folder and the editor inside it. Anvil needs the source in a folder above its exe.</summary>
public sealed class Checkout(string root)
{
    private const string Repository = "https://github.com/pmdroide/obsidian.git";

    public string Root { get; } = Path.GetFullPath(root);
    public string EditorFolder => Path.Combine(Root, "Builds", "Anvil");
    public string EditorExe => Path.Combine(EditorFolder, "Anvil.exe");
    public bool Exists => IsCheckout(Root);

    public static bool IsCheckout(string folder) =>
        File.Exists(Path.Combine(folder, "Engine", "Engine.csproj")) && File.Exists(Path.Combine(folder, "Engine", "Content", "Content.mgcb"));

    /// <summary>The checkout a folder is in, or null.</summary>
    public static string? FindAbove(string folder)
    {
        for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
            if (IsCheckout(dir.FullName)) return dir.FullName;
        return null;
    }

    public void Clone(string reference)
    {
        if (Directory.Exists(Root) && Directory.EnumerateFileSystemEntries(Root).Any())
            throw new SetupException($"{Root} is not empty and is not an Obsidian checkout. Choose another folder.");
        if (Shell.Run("git", null, "clone", "--branch", reference, "--", Repository, Root) != 0 || !Exists)
            throw new SetupException("The source could not be downloaded. See Git's message above.");
    }

    public string? CurrentTag() => Shell.Read("git", Root, "describe", "--tags", "--exact-match");

    /// <summary>The branch checked out, or null when on a tag (how setup installs a release).</summary>
    public string? CurrentBranch() => Shell.Read("git", Root, "symbolic-ref", "--short", "-q", "HEAD");

    /// <summary>Setup installs a release's tag, or main when there is none. Any other branch is someone's own work.</summary>
    public bool CanSwitchRelease() => CurrentBranch() is null or "main";

    /// <summary>Moves the source to a release. Git refuses, and changes nothing, rather than overwrite local changes.</summary>
    public void SwitchTo(string tag)
    {
        if (!CanSwitchRelease()) throw new SetupException($"{Root} is on the branch {CurrentBranch()}, so it was not changed. Update it with Git.");
        if (Shell.Run("git", Root, "fetch", "origin", $"refs/tags/{tag}:refs/tags/{tag}") != 0)
            throw new SetupException("The new source could not be downloaded. See Git's message above.");
        int code = CurrentBranch() == null ? Shell.Run("git", Root, "checkout", "--detach", $"refs/tags/{tag}")
            : Shell.Run("git", Root, "merge", "--ff-only", $"refs/tags/{tag}");
        if (code != 0) throw new SetupException("The source was not updated: it has changes of your own in the way (see Git's message above). " +
                                               "Commit or move them, then update again.");
    }

    /// <summary>What importing assets needs besides the editor: mgcb, and the content extension Content.mgcb loads.</summary>
    public void PrepareContentTools()
    {
        if (Shell.Run("dotnet", Path.Combine(Root, "Engine"), "tool", "restore") != 0
            || Shell.Run("dotnet", Root, "build", Path.Combine("ContentPipeline", "ContentPipeline.csproj"), "-c", "Release", "-v", "q", "-nologo") != 0)
            throw new SetupException("The content tools could not be prepared. See the messages above.");
    }

    public void BuildEditor()
    {
        string script = Path.Combine(Root, "Tools", "Scripts", "build-editor.ps1");
        if (!File.Exists(script)) throw new SetupException("This version of the source has no Tools\\Scripts\\build-editor.ps1. Use a newer --ref.");
        if (Shell.Run("powershell", Root, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script) != 0 || !File.Exists(EditorExe))
            throw new SetupException("The editor could not be built. See the messages above.");
    }

    public void InstallEditor(Release release, Prompt prompt)
    {
        string temp = Path.Combine(Root, "Builds", ".setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try { Unpack(release.Download(temp, prompt), temp, prompt); }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { prompt.Say($"You can delete {temp}."); } }
    }

    /// <summary>Puts the zip's Anvil folder in Builds. An editor that was there is kept next to it.</summary>
    public void Unpack(string zip, string temp, Prompt prompt)
    {
        prompt.Say("Unpacking...");
        string unpacked = Path.Combine(temp, "files");
        ZipFile.ExtractToDirectory(zip, unpacked);
        string folder = Path.Combine(unpacked, "Anvil");
        if (!File.Exists(Path.Combine(folder, "Anvil.exe"))) throw new SetupException("The downloaded zip has no Anvil\\Anvil.exe.");
        try
        {
            if (Directory.Exists(EditorFolder))
            {
                string old = EditorFolder + "-old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.Move(EditorFolder, old);
                prompt.Say($"The previous editor is in {old}. Delete it when you don't need it.");
            }
            Directory.Move(folder, EditorFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new SetupException($"{EditorFolder} could not be replaced. Close Anvil and run setup again."); }
    }

    public bool EditorIsRunning() => Process.GetProcessesByName("Anvil").Any(process =>
    {
        using (process)
            try { return string.Equals(process.MainModule?.FileName, EditorExe, StringComparison.OrdinalIgnoreCase); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    });

    public void CreateShortcut(Prompt prompt)
    {
        string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Anvil.lnk");
        // The paths go through the environment, so no character in them can be read as a command.
        Environment.SetEnvironmentVariable("OBSIDIAN_LINK", link);
        Environment.SetEnvironmentVariable("OBSIDIAN_EXE", EditorExe);
        const string script = "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:OBSIDIAN_LINK);$s.TargetPath=$env:OBSIDIAN_EXE;" +
                              "$s.WorkingDirectory=(Split-Path $env:OBSIDIAN_EXE);$s.Save()";
        bool made = Shell.Read("powershell", null, "-NoProfile", "-Command", script) != null && File.Exists(link);
        prompt.Say(made ? $"Shortcut: {link}" : "The desktop shortcut could not be created.");
    }
}
