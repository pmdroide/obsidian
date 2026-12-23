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
            // Content paths are relative to the game's folder, but `dotnet run` and shells start it elsewhere.
            // File arguments are made absolute first (LookDevCapture reads them when first touched).
            _ = Logic.LookDevCapture.Active;
            Logic.ModelCommand.Parse(args);
            Networking.NetworkTestOptions.Parse(args);
            System.IO.Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            try
            {
                using (var game = new Engine())
                    game.Run();
            }
            catch (Exception ex)
            {
                // WinExe has no console, so an unhandled exception would otherwise vanish.
                // Report here (game-thread state still intact), then rethrow so Windows Error Reporting sees it.
                Logic.CrashHandler.ReportFatal(ex, "Engine main loop");
                throw;
            }
        }
    }
#endif
}
