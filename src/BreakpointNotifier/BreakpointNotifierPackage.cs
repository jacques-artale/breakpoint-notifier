using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using BreakpointNotifier.Diagnostics;
using BreakpointNotifier.Options;
using BreakpointNotifier.Services;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace BreakpointNotifier;

[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[InstalledProductRegistration("Breakpoint Notifier", "Sends a Windows notification when breakpoints are hit.", "1.0.6")]
[ProvideOptionPage(typeof(GeneralOptions), "Breakpoint Notifier", "General", 0, 0, true)]
[ProvideBindingPath]
[ProvideAutoLoad(UIContextGuids80.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(UIContextGuids80.Debugging, PackageAutoLoadFlags.BackgroundLoad)]
[Guid(PackageGuidString)]
public sealed class BreakpointNotifierPackage : AsyncPackage
{
    public const string PackageGuidString = "495ed333-7e8a-4a70-81fb-02925901ff8c";

    private const string ActivityLogSource = nameof(BreakpointNotifier);

    private IDebuggerMonitorService? _debuggerMonitorService;
    private IVsActivityLog? _activityLog;

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        DiagnosticLog.Info("InitializeAsync started.");
        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

        _activityLog = await GetServiceAsync(typeof(SVsActivityLog)) as IVsActivityLog;
        var dte = await GetServiceAsync(typeof(DTE)) as DTE2;
        if (dte is null)
        {
            LogError("Failed to initialize extension: could not resolve DTE service.");
            return;
        }

        var toastService = new WindowsToastService(_activityLog);
        var aggressiveAlertService = new AggressiveAlertService(_activityLog);
        _debuggerMonitorService = new DebuggerMonitorService(this, dte, toastService, aggressiveAlertService, _activityLog);
        try
        {
            _debuggerMonitorService.Start();
            DiagnosticLog.Info("Debugger monitor service started.");
        }
        catch (Exception ex)
        {
            LogError($"Failed to start debugger monitor service: {ex.Message}");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _debuggerMonitorService is not null)
        {
            try
            {
                JoinableTaskFactory.Run(async delegate
                {
                    await JoinableTaskFactory.SwitchToMainThreadAsync();
                    _debuggerMonitorService.Stop();
                });
            }
            catch (Exception ex)
            {
                LogError($"Error while disposing debugger monitor service: {ex.Message}");
            }
        }

        base.Dispose(disposing);
    }

    internal GeneralOptions GetGeneralOptions()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return (GeneralOptions)GetDialogPage(typeof(GeneralOptions));
    }

    private void LogError(string message)
    {
        DiagnosticLog.Error(message);
        _activityLog?.LogEntry((uint)__ACTIVITYLOG_ENTRYTYPE.ALE_ERROR, ActivityLogSource, message);
    }
}
