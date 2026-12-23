using System;
using System.Globalization;
using System.IO;

namespace Engine.Networking;

/// <summary>
/// The scripted two-player test of the MultiplayerTest scene (see Docs/markdown/Steam_Multiplayer.md):
/// <code>--net-test host|join [--net-seconds 45] [--net-report report.json]</code>
/// </summary>
public static class NetworkTestOptions
{
    /// <summary>"host", "join", or null when this is not a test run.</summary>
    public static string Role { get; private set; }
    public static bool Active => Role != null;
    public static bool Hosting => Role == "host";
    public static float Seconds { get; private set; } = 45f;
    public static string ReportPath { get; private set; }

    /// <summary>Call before the current directory changes: the report path is made absolute.</summary>
    public static void Parse(string[] args)
    {
        Role = null;
        Seconds = 45f;
        string report = "net-report.json";
        for (int i = 0; i + 1 < args.Length; i++)
        {
            string next = args[i + 1];
            if (args[i] == "--net-test" && next is "host" or "join") Role = next;
            else if (args[i] == "--net-seconds" && float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float s))
                Seconds = Math.Clamp(s, 5f, 3600f);
            else if (args[i] == "--net-report") report = next;
        }
        ReportPath = Path.GetFullPath(report);
    }
}
