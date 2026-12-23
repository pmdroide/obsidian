using System;
using System.IO;
using System.Diagnostics;

namespace Obsidian.Setup;

/// <summary>Questions to the user. With --yes every question takes its default.</summary>
public sealed class Prompt(TextReader input, TextWriter output, bool automatic)
{
    public bool Automatic => automatic;
    public void Say(string text = "") => output.WriteLine(text);
    public void Step(string text) => output.WriteLine($"\n==> {text}");
    public void Progress(string text) => output.Write("\r" + text.PadRight(40));

    public string Ask(string question, string fallback)
    {
        if (automatic) return fallback;
        output.Write(question);
        string answer = (input.ReadLine() ?? throw new SetupException("No answer was given. Use --yes to run without questions.")).Trim();
        return answer.Length == 0 ? fallback : answer;
    }

    public bool Confirm(string question) =>
        Ask(question + " [Y/n]: ", "y").StartsWith("y", StringComparison.OrdinalIgnoreCase);
}

public static class Shell
{
    /// <summary>Runs a program with its output on the console and returns its exit code.</summary>
    public static int Run(string file, string? folder, params string[] arguments)
    {
        using var process = Start(file, folder, false, arguments);
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>Runs a program and returns what it printed, or null when it is missing or fails.</summary>
    public static string? Read(string file, string? folder, params string[] arguments)
    {
        try
        {
            using var process = Start(file, folder, true, arguments);
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            string text = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? text.Trim() : null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    private static Process Start(string file, string? folder, bool capture, string[] arguments)
    {
        var info = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = false, WorkingDirectory = folder ?? "",
            RedirectStandardOutput = capture, RedirectStandardError = capture,
        };
        return Process.Start(info) ?? throw new SetupException($"{file} did not start.");
    }

    public static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}
