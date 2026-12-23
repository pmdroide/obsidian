using System.Runtime.InteropServices;

namespace Obsidian.Setup;

public static class Program
{
    public static int Main(string[] args)
    {
        int code;
        bool updated = false;
        try
        {
            var options = SetupOptions.Parse(args);
            code = Run(options);
            updated = options.Update && code == 0; // Anvil is starting again: don't leave the window waiting
        }
        catch (SetupException ex) { Console.Error.WriteLine("\n" + ex.Message); code = 1; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { Console.Error.WriteLine("\nSetup stopped: " + ex.Message); code = 1; }
        // Double-clicked: the window would close before anyone could read it.
        if (!updated && !Console.IsInputRedirected && GetConsoleProcessList(new uint[2], 2) == 1)
        {
            Console.Write("\nPress Enter to close.");
            Console.ReadLine();
        }
        return code;
    }

    private static int Run(SetupOptions options)
    {
        var prompt = new Prompt(Console.In, Console.Out, options.Yes);
        if (options.Help) { prompt.Say(SetupOptions.HelpText); return 0; }
        prompt.Say("Obsidian setup");
        if (options.Update)
        {
            var installed = new Checkout(options.Directory ?? throw new SetupException("--update needs --dir."));
            // No questions: FMOD is copied from the source's own copy, or stays missing.
            var silent = new Prompt(Console.In, Console.Out, automatic: true);
            Updater.Run(installed, options, silent, target => InstallFmod(target, options, silent));
            return 0;
        }

        string suggested = options.Directory ?? Checkout.FindAbove(AppContext.BaseDirectory) ?? Checkout.FindAbove(Environment.CurrentDirectory)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Obsidian");
        bool ask = options.Directory == null && !options.Check;
        var checkout = new Checkout((ask ? prompt.Ask($"Folder [{suggested}]: ", suggested) : suggested).Trim('"'));
        if (options.Check) return Report(checkout, prompt);
        if (options.FmodOnly && !checkout.Exists) throw new SetupException($"{checkout.Root} is not an Obsidian checkout.");

        if (!options.FmodOnly)
        {
            prompt.Step("Checking Git and .NET");
            Prerequisites.Ensure(prompt);
        }

        bool needEditor = !options.FmodOnly && (options.UpdateEditor || !File.Exists(checkout.EditorExe));
        if (needEditor && checkout.EditorIsRunning()) throw new SetupException("Anvil is running from this folder. Close it and run setup again.");
        Release? release = needEditor && !options.FromSource ? Release.FindLatest() : null;

        if (!options.FmodOnly)
        {
            prompt.Step("Engine source");
            if (checkout.Exists) prompt.Say($"Using the source in {checkout.Root}. It is not changed or updated.");
            else checkout.Clone(options.Ref ?? release?.Tag ?? "main");
        }

        bool sound = true;
        if (!options.SkipFmod)
        {
            prompt.Step("FMOD (sound)");
            sound = InstallFmod(checkout, options, prompt);
        }

        if (needEditor)
        {
            prompt.Step("Anvil editor");
            checkout.PrepareContentTools();
            // The released editor only fits the source it was built from.
            if (release != null && checkout.CurrentTag() == release.Tag) checkout.InstallEditor(release, prompt);
            else
            {
                prompt.Say("Building it from the source. The first build takes a few minutes.");
                checkout.BuildEditor();
            }
            // The editor has its own copy of the DLLs, and it wasn't there yet.
            if (!options.SkipFmod && sound) InstallFmod(checkout, options, prompt);
        }
        if (!options.FmodOnly && !options.NoShortcut && prompt.Confirm("\nCreate a desktop shortcut for Anvil?")) checkout.CreateShortcut(prompt);

        prompt.Say(options.FmodOnly ? "" : $"\nDone. Start the editor with {checkout.EditorExe}");
        if (options.SkipFmod || sound) return 0;
        prompt.Say("There is no sound yet. When you have FMOD, run setup again with --fmod-only.");
        return options.FmodOnly ? 1 : 0;
    }

    private static bool InstallFmod(Checkout checkout, SetupOptions options, Prompt prompt) => Fmod.Install(checkout.Root, options.FmodPath, prompt,
        Fmod.DefaultFolders().ToList(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

    private static int Report(Checkout checkout, Prompt prompt)
    {
        bool complete = true;
        void Line(string name, bool ok, string detail) { complete &= ok; prompt.Say($"{(ok ? "[ok]     " : "[missing]")} {name}: {detail}"); }
        Line("Git", Prerequisites.HasGit(), "downloads the source");
        Line(".NET 10 SDK", Prerequisites.HasSdk(), "builds games and assets");
        Line("Engine source", checkout.Exists, checkout.Root);
        Line("Anvil editor", File.Exists(checkout.EditorExe), checkout.EditorExe);
        foreach (string folder in Fmod.Targets(checkout.Root))
            Line("FMOD " + Fmod.Version, Fmod.Problem(folder) == null, Fmod.Problem(folder) is string problem ? $"{folder} ({problem})" : folder);
        return complete ? 0 : 1;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList(uint[] processes, uint count);
}
