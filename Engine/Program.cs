using System;

namespace Engine
{
#if WINDOWS || LINUX
    /// <summary>
    /// The main class.
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Logic.CrashHandler.Install("Obsidian", args);
            if (args.Length > 0) Logic.CommandLine.AttachConsole();
            if (Array.IndexOf(args, "--help") >= 0)
            {
                Console.Write(Logic.CommandLine.Help());
                return;
            }
            if (Logic.CommandLine.UnknownFlag(args) is { } unknown)
            {
                Console.WriteLine(unknown);
                Environment.ExitCode = 1;
                return;
            }
            // Content paths are relative to the game's folder, but `dotnet run` and shells start it elsewhere.
            // File arguments are made absolute first (LookDevCapture reads them when first touched).
            _ = Logic.LookDevCapture.Active;
            Logic.ModelCommand.Parse(args);
            Logic.MapCommand.Parse(args);
            Networking.NetworkTestOptions.Parse(args);
            System.IO.Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            try
            {
                // Nobody sits in front of a command-line run to close a crash window.
                if (Logic.LookDevCapture.Active || Logic.ModelCommand.Active || Logic.MapCommand.Active) Logic.CrashHandler.ShowDialogs = false;
                using (var game = new Engine())
                    game.Run();
                if (Logic.LookDevCapture.Active) Logic.CommandLine.Finish();
            }
            catch (Exception ex)
            {
                // WinExe has no console, so an unhandled exception would otherwise vanish.
                // Report here (game-thread state still intact), then rethrow so Windows Error Reporting sees it.
                Logic.CrashHandler.ReportFatal(ex, "Engine main loop");
                if (!Logic.LookDevCapture.Active) throw;
                Logic.CommandLine.RequestEnd(false, "crashed: " + ex.GetType().Name + ": " + ex.Message);
                Logic.CommandLine.Finish();
            }
        }
    }
#endif
}
