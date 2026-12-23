namespace Obsidian.Setup;

/// <summary>Git and the .NET SDK: the engine's source comes with Git, and Anvil builds games and assets with the SDK.</summary>
public static class Prerequisites
{
    private const int SdkMajor = 10;

    public static bool HasGit() => Shell.Read("git", null, "--version") != null;
    public static bool HasSdk() => IsSdkListed(Shell.Read("dotnet", null, "--list-sdks"));

    public static bool IsSdkListed(string? list) => (list ?? "").Split('\n')
        .Any(line => int.TryParse(line.Split('.')[0], out int major) && major >= SdkMajor);

    public static void Ensure(Prompt prompt)
    {
        Ensure(prompt, "Git", HasGit, "Git.Git", "https://git-scm.com/download/win", @"Git\cmd");
        Ensure(prompt, $".NET {SdkMajor} SDK", HasSdk, $"Microsoft.DotNet.SDK.{SdkMajor}", $"https://dotnet.microsoft.com/download/dotnet/{SdkMajor}.0", "dotnet");
    }

    private static void Ensure(Prompt prompt, string name, Func<bool> installed, string package, string page, string folder)
    {
        if (installed()) { prompt.Say($"{name}: found"); return; }
        if (Shell.Read("winget", null, "--version") == null)
            throw new SetupException($"{name} is missing. Install it from {page} and run setup again.");
        if (!prompt.Confirm($"{name} is missing. Install it with winget (Microsoft's package manager)?"))
            throw new SetupException($"{name} is needed. Install it from {page} and run setup again.");
        Shell.Run("winget", null, "install", "--id", package, "-e", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements");
        // The new program is on the PATH of new processes only, not on this one's.
        string bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), folder);
        Environment.SetEnvironmentVariable("PATH", bin + ";" + Environment.GetEnvironmentVariable("PATH"));
        if (!installed()) throw new SetupException($"{name} could not be installed. Install it from {page} and run setup again.");
    }
}
