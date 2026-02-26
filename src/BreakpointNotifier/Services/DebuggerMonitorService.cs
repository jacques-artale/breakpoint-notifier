using System;
using BreakpointNotifier.Diagnostics;
using BreakpointNotifier.Options;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace BreakpointNotifier.Services;

internal sealed class DebuggerMonitorService : IDebuggerMonitorService
{
    private const string ActivityLogSource = nameof(BreakpointNotifier);
    private static readonly TimeSpan NotificationDebounceWindow = TimeSpan.FromMilliseconds(300);

    private readonly BreakpointNotifierPackage _package;
    private readonly DTE2 _dte;
    private readonly IBreakNotificationService _breakNotificationService;
    private readonly IVsActivityLog? _activityLog;

    private DebuggerEvents? _debuggerEvents;
    private bool _isSubscribed;
    private DateTimeOffset _lastNotificationAtUtc = DateTimeOffset.MinValue;

    public DebuggerMonitorService(
        BreakpointNotifierPackage package,
        DTE2 dte,
        IBreakNotificationService breakNotificationService,
        IVsActivityLog? activityLog)
    {
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _dte = dte ?? throw new ArgumentNullException(nameof(dte));
        _breakNotificationService = breakNotificationService ?? throw new ArgumentNullException(nameof(breakNotificationService));
        _activityLog = activityLog;
    }

    public void Start()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_isSubscribed)
        {
            return;
        }

        _debuggerEvents = _dte.Events.DebuggerEvents;
        _debuggerEvents.OnEnterBreakMode += OnEnterBreakMode;
        _isSubscribed = true;
        LogInfo("Subscribed to debugger break mode events.");
    }

    public void Stop()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!_isSubscribed)
        {
            return;
        }

        if (_debuggerEvents is not null)
        {
            _debuggerEvents.OnEnterBreakMode -= OnEnterBreakMode;
            _debuggerEvents = null;
        }

        _isSubscribed = false;
        LogInfo("Unsubscribed from debugger break mode events.");
    }

    private void OnEnterBreakMode(dbgEventReason reason, ref dbgExecutionAction executionAction)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _ = executionAction;

        if (!IsBreakpointReason(reason))
        {
            return;
        }

        if (!IsNotificationEnabled())
        {
            return;
        }

        if (IsDebounced())
        {
            return;
        }

        _breakNotificationService.NotifyBreakpointHit();
    }

    internal static bool IsBreakpointReason(dbgEventReason reason)
    {
        return reason == dbgEventReason.dbgEventReasonBreakpoint;
    }

    private bool IsNotificationEnabled()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        try
        {
            GeneralOptions options = _package.GetGeneralOptions();
            return options.Enabled;
        }
        catch (Exception ex)
        {
            LogError($"Failed to read extension options, defaulting to enabled: {ex.Message}");
            return true;
        }
    }

    private bool IsDebounced()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var isDebounced = nowUtc - _lastNotificationAtUtc <= NotificationDebounceWindow;
        if (!isDebounced)
        {
            _lastNotificationAtUtc = nowUtc;
        }

        return isDebounced;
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
