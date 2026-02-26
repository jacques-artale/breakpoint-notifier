using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using BreakpointNotifier.Diagnostics;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell.Interop;

namespace BreakpointNotifier.Services;

internal sealed class WindowsToastService : IBreakNotificationService
{
    private const string ActivityLogSource = nameof(BreakpointNotifier);
    private const string ToastHostExeName = "BreakpointNotifier.ToastHost.exe";
    private const string DefaultTitle = "Breakpoint hit";
    private const string DefaultMessage = "Execution paused at a breakpoint in Visual Studio.";

    private readonly IVsActivityLog? _activityLog;

    public WindowsToastService(IVsActivityLog? activityLog)
    {
        _activityLog = activityLog;
    }

    public void NotifyBreakpointHit()
    {
        try
        {
            string toastHostPath = ResolveToastHostPath();
            if (string.IsNullOrWhiteSpace(toastHostPath) || !File.Exists(toastHostPath))
            {
                LogError("Failed to display breakpoint notification toast: toast host executable was not found.");
                return;
            }

            var titleArg = Convert.ToBase64String(Encoding.UTF8.GetBytes(DefaultTitle));
            var messageArg = Convert.ToBase64String(Encoding.UTF8.GetBytes(DefaultMessage));
            string arguments = $"--title-b64 {titleArg} --message-b64 {messageArg}";
            string workingDirectory = Path.GetDirectoryName(toastHostPath) ?? string.Empty;

            if (IsProcessElevated())
            {
                if (UnelevatedProcessLauncher.TryLaunchViaShell(
                        toastHostPath,
                        arguments,
                        workingDirectory,
                        out string launcherError))
                {
                    LogInfo($"Breakpoint notification dispatched via unelevated launcher at '{toastHostPath}'.");
                    return;
                }

                LogError($"Unelevated shell launch failed. Falling back to direct launch. Details: {launcherError}");
            }

            var processStartInfo = new ProcessStartInfo
            {
                FileName = toastHostPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                WorkingDirectory = workingDirectory,
                Arguments = arguments
            };

            using Process? process = Process.Start(processStartInfo);
            if (process is null)
            {
                LogError("Failed to display breakpoint notification toast: toast host process did not start.");
                return;
            }

            if (process.WaitForExit(5000))
            {
                if (process.ExitCode != 0)
                {
                    string stdErr = process.StandardError.ReadToEnd();
                    LogError($"Toast host exited with code {process.ExitCode}. stderr: {stdErr}");
                    return;
                }
            }
            else
            {
                LogInfo("Toast host did not exit within timeout; continuing.");
            }

            LogInfo($"Breakpoint notification dispatched via toast host at '{toastHostPath}'.");
        }
        catch (Exception ex)
        {
            LogError($"Failed to display breakpoint notification toast: {ex.Message}");
        }
    }

    private static bool IsProcessElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static string ResolveToastHostPath()
    {
        string assemblyDirectory = Path.GetDirectoryName(typeof(WindowsToastService).Assembly.Location) ?? string.Empty;
        string packagedWinX64Path = Path.Combine(assemblyDirectory, "ToastHost", "win-x64", ToastHostExeName);
        if (File.Exists(packagedWinX64Path))
        {
            return packagedWinX64Path;
        }

        string packagedPath = Path.Combine(assemblyDirectory, "ToastHost", ToastHostExeName);
        if (File.Exists(packagedPath))
        {
            return packagedPath;
        }

        string siblingDebugWinX64Path = Path.GetFullPath(Path.Combine(
            assemblyDirectory,
            "..",
            "..",
            "..",
            "..",
            "BreakpointNotifier.ToastHost",
            "bin",
            "Debug",
            "net8.0-windows10.0.19041.0",
            "win-x64",
            ToastHostExeName));
        if (File.Exists(siblingDebugWinX64Path))
        {
            return siblingDebugWinX64Path;
        }

        string siblingDebugPath = Path.GetFullPath(Path.Combine(
            assemblyDirectory,
            "..",
            "..",
            "..",
            "..",
            "BreakpointNotifier.ToastHost",
            "bin",
            "Debug",
            "net8.0-windows10.0.19041.0",
            ToastHostExeName));
        if (File.Exists(siblingDebugPath))
        {
            return siblingDebugPath;
        }

        string siblingReleaseWinX64Path = Path.GetFullPath(Path.Combine(
            assemblyDirectory,
            "..",
            "..",
            "..",
            "..",
            "BreakpointNotifier.ToastHost",
            "bin",
            "Release",
            "net8.0-windows10.0.19041.0",
            "win-x64",
            ToastHostExeName));
        if (File.Exists(siblingReleaseWinX64Path))
        {
            return siblingReleaseWinX64Path;
        }

        string siblingReleasePath = Path.GetFullPath(Path.Combine(
            assemblyDirectory,
            "..",
            "..",
            "..",
            "..",
            "BreakpointNotifier.ToastHost",
            "bin",
            "Release",
            "net8.0-windows10.0.19041.0",
            ToastHostExeName));
        if (File.Exists(siblingReleasePath))
        {
            return siblingReleasePath;
        }

        string appDomainWinX64Path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ToastHost", "win-x64", ToastHostExeName);
        if (File.Exists(appDomainWinX64Path))
        {
            return appDomainWinX64Path;
        }

        string appDomainBasePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ToastHost", ToastHostExeName);
        if (File.Exists(appDomainBasePath))
        {
            return appDomainBasePath;
        }

        return string.Empty;
    }

    private void LogInfo(string message)
    {
        DiagnosticLog.Info(message);
        _activityLog?.LogEntry((uint)__ACTIVITYLOG_ENTRYTYPE.ALE_INFORMATION, ActivityLogSource, message);
    }

    private void LogError(string message)
    {
        DiagnosticLog.Error(message);
        _activityLog?.LogEntry((uint)__ACTIVITYLOG_ENTRYTYPE.ALE_ERROR, ActivityLogSource, message);
    }
}
