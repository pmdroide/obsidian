using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Obsidian.Setup;

/// <summary>
/// FMOD's license doesn't let this project ship its DLLs, and the download needs a free account. Setup therefore uses
/// the copy the user got from fmod.com: it finds it, checks the version and copies it where the engine looks.
/// </summary>
public static class Fmod
{
    /// <summary>The only version FmodForFoxes 3.2.0 accepts.</summary>
    public const string Version = "2.02.25";
    private const string Page = "https://www.fmod.com/download";
    private static readonly string[] Files = ["fmod.dll", "fmodL.dll"];
    private const string InSdk = @"api\core\lib\x64";

    /// <summary>The folders of a checkout that need the DLLs: the source (game builds) and the installed editor.</summary>
    public static IEnumerable<string> Targets(string root)
    {
        yield return Path.Combine(root, "Engine", "thirdparty", "fmod");
        string editor = Path.Combine(root, "Builds", "Anvil");
        if (File.Exists(Path.Combine(editor, "Anvil.exe"))) yield return editor;
    }

    public static bool IsInstalled(string root) => Targets(root).All(folder => Problem(folder) == null);

    /// <summary>Null when the folder holds the right DLLs, else what is wrong.</summary>
    public static string? Problem(string folder)
    {
        foreach (string name in Files)
        {
            string path = Path.Combine(folder, name);
            if (!File.Exists(path)) return $"{name} is missing";
            string? version = ReadVersion(path);
            if (version != Version) return $"{name} is version {version ?? "unknown"}, not {Version}";
            if (!IsX64(path)) return $"{name} is not the x64 file";
        }
        return null;
    }

    private static string? ReadVersion(string path) => ParseVersion(FileVersionInfo.GetVersionInfo(path).FileVersion);

    /// <summary>"2.2.25 (build 147536)" -> "2.02.25", the way FMOD writes its versions.</summary>
    public static string? ParseVersion(string? text)
    {
        var match = Regex.Match(text ?? "", @"^(\d+)\.(\d+)\.(\d+)");
        return match.Success ? $"{int.Parse(match.Groups[1].Value)}.{int.Parse(match.Groups[2].Value):D2}.{int.Parse(match.Groups[3].Value):D2}" : null;
    }

    private static bool IsX64(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.BaseStream.Length < 0x40) return false;
        reader.BaseStream.Position = 0x3C;
        int header = reader.ReadInt32();
        if (header < 0 || header + 6 > reader.BaseStream.Length) return false;
        reader.BaseStream.Position = header + 4;
        return reader.ReadUInt16() == 0x8664;
    }

    public static IEnumerable<string> DefaultFolders() =>
        new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "FMOD SoundSystem", "FMOD Studio API Windows", InSdk));

    /// <summary>The folder with usable DLLs for a path the user gave: a DLL, its folder, or the FMOD Engine folder.</summary>
    public static string Resolve(string path)
    {
        path = Path.GetFullPath(path.Trim('"'));
        string folder = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        string inSdk = Path.Combine(folder, InSdk);
        if (Directory.Exists(inSdk)) folder = inSdk;
        return Problem(folder) is string problem ? throw new SetupException($"Can't use {folder}: {problem}.") : folder;
    }

    /// <summary>Adds the DLLs wherever they are missing or the wrong version. False when the user has no FMOD yet.</summary>
    public static bool Install(string root, string? given, Prompt prompt, IReadOnlyList<string> searchFolders, string downloads)
    {
        if (given == null && IsInstalled(root)) { prompt.Say($"FMOD {Version}: already in place"); return true; }
        string? source = given != null ? Resolve(given)
            : Targets(root).Concat(searchFolders).FirstOrDefault(folder => Problem(folder) == null);
        foreach (string folder in searchFolders.Where(Directory.Exists))
            if (source == null) prompt.Say($"Found FMOD in {folder}, but {Problem(folder)}.");
        source ??= AskForFmod(prompt, searchFolders, downloads);
        if (source == null) return false;

        foreach (string target in Targets(root))
        {
            if (Path.GetFullPath(target).Equals(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(target);
            foreach (string name in Files)
                try { File.Copy(Path.Combine(source, name), Path.Combine(target, name), overwrite: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { throw new SetupException($"Could not write {Path.Combine(target, name)}. Close Anvil and any running game, then run setup again."); }
            prompt.Say($"FMOD {Version}: copied to {target}");
        }
        return true;
    }

    private static string? AskForFmod(Prompt prompt, IReadOnlyList<string> searchFolders, string downloads)
    {
        prompt.Say($"""
            Sound needs FMOD Engine {Version}. Its license doesn't let Obsidian include it, so you download it yourself:
              1. Sign in at {Page} (the account is free).
              2. Under "FMOD Engine", choose version {Version} and download it for Windows.
            Setup does the rest. Without it everything works except sound.
            """);
        if (prompt.Automatic) return null;
        if (prompt.Confirm("Open the download page now?")) Shell.Open(Page);
        while (true)
        {
            string answer = prompt.Ask("Press Enter when the download is done, type the path of fmod.dll, or S to skip: ", "");
            if (answer.Equals("s", StringComparison.OrdinalIgnoreCase)) return null;
            if (answer.Length > 0)
            {
                try { return Resolve(answer); }
                catch (SetupException ex) { prompt.Say(ex.Message); continue; }
            }
            string? Installed() => searchFolders.FirstOrDefault(folder => Problem(folder) == null);
            if (Installed() is string ready) return ready;
            string? installer = FindInstaller(downloads);
            if (installer == null) { prompt.Say($"No FMOD Engine {Version} installer in {downloads}."); continue; }
            if (!prompt.Confirm($"Run {Path.GetFileName(installer)}? Keep its default folder. Windows asks for permission")) continue;
            try { using var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }); process?.WaitForExit(); }
            catch (System.ComponentModel.Win32Exception) { prompt.Say("The FMOD installer was not started."); }
            if (Installed() is string installed) return installed;
            prompt.Say($"FMOD {Version} was not found in its default folder. If you chose another one, type its path.");
        }
    }

    /// <summary>The newest FMOD Engine installer of the right version in the downloads folder.</summary>
    public static string? FindInstaller(string downloads) => !Directory.Exists(downloads) ? null
        : new DirectoryInfo(downloads).EnumerateFiles("fmodstudioapi*win*.exe")
            .Where(file => file.Name.Contains(Version.Replace(".", "")))
            .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault()?.FullName;
}
