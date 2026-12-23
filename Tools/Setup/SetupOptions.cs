using System;
namespace Obsidian.Setup;

/// <summary>A problem the user can act on; its message is shown as is.</summary>
public sealed class SetupException(string message) : Exception(message);

public sealed class SetupOptions
{
    public string? Directory { get; private set; }
    public string? Ref { get; private set; }
    public string? FmodPath { get; private set; }
    public bool Yes { get; private set; }
    public bool FromSource { get; private set; }
    public bool SkipFmod { get; private set; }
    public bool FmodOnly { get; private set; }
    public bool UpdateEditor { get; private set; }
    public bool Update { get; private set; }
    public int? WaitPid { get; private set; }
    public bool NoShortcut { get; private set; }
    public bool Check { get; private set; }
    public bool Help { get; private set; }

    public static SetupOptions Parse(string[] args)
    {
        var options = new SetupOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string Value() => i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i]
                : throw new SetupException($"{args[i]} needs a value. See --help.");
            switch (args[i].ToLowerInvariant())
            {
                case "--dir": options.Directory = Value(); break;
                case "--ref":
                    options.Ref = Value();
                    if (options.Ref.StartsWith('-')) throw new SetupException("--ref must be a branch or tag name.");
                    break;
                case "--fmod": options.FmodPath = Value(); break;
                case "--yes" or "-y": options.Yes = true; break;
                case "--from-source": options.FromSource = true; break;
                case "--skip-fmod": options.SkipFmod = true; break;
                case "--fmod-only": options.FmodOnly = true; break;
                case "--update-editor": options.UpdateEditor = true; break;
                case "--update": options.Update = true; break;
                case "--wait-pid":
                    options.WaitPid = int.TryParse(Value(), out int pid) ? pid : throw new SetupException("--wait-pid needs a process id.");
                    break;
                case "--no-shortcut": options.NoShortcut = true; break;
                case "--check": options.Check = true; break;
                case "--help" or "-h" or "-?": options.Help = true; break;
                default: throw new SetupException($"Unknown option {args[i]}. See --help.");
            }
        }
        if (options.FmodOnly && options.SkipFmod) throw new SetupException("Use --fmod-only or --skip-fmod, not both.");
        return options;
    }

    public const string HelpText = """
        Obsidian setup (Windows x64)

        obsidian-setup [options]

        Downloads the engine's source, installs the Anvil editor in it and adds the FMOD
        sound files. Run it again at any time: finished steps are skipped.

        --dir PATH        Where to install, or an existing checkout to complete.
        --ref NAME        Branch or tag to download (default: the latest release, else main).
        --from-source     Build the editor on this PC (from main, or --ref) instead of downloading it.
        --update-editor   Replace an editor that is already installed.
        --update          Move the source and the editor to the latest release (needs --dir).
        --wait-pid ID     With --update: first wait for this process (Anvil) to close.
        --fmod PATH       fmod.dll, or a folder holding the FMOD Engine files.
        --fmod-only       Only add the FMOD files to an existing checkout.
        --skip-fmod       Install without sound.
        --no-shortcut     Don't create a desktop shortcut.
        --check           Show what is installed and missing; change nothing.
        --yes, -y         Don't ask. Also installs Git and the .NET SDK if they are missing.
        --help            Show this help.
        """;
}
