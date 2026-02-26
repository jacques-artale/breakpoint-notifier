using System;
using System.IO;

namespace BreakpointNotifier.Diagnostics;

internal static class DiagnosticLog
{
    private static readonly object SyncRoot = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BreakpointNotifier");
    private static readonly string LogPath = Path.Combine(LogDirectory, "diagnostic.log");

    internal static void Info(string message)
    {
        Write("INFO", message);
    }

    internal static void Error(string message)
    {
        Write("ERROR", message);
    }

    internal static string GetPath()
    {
        return LogPath;
    }

    private static void Write(string level, string message)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            string line = $"{DateTimeOffset.UtcNow:O} [{level}] {message}{Environment.NewLine}";
            lock (SyncRoot)
            {
                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // Never allow diagnostic logging failures to impact debugging.
        }
    }
}
