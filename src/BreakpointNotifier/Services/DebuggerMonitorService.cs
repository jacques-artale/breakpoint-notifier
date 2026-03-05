using System;
using System.Runtime.InteropServices;
using System.Threading;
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
    private static readonly TimeSpan FocusPollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan FocusStealGraceWindow = TimeSpan.FromSeconds(2);
    private static readonly uint CurrentProcessId = unchecked((uint)global::System.Diagnostics.Process.GetCurrentProcess().Id);

    private readonly BreakpointNotifierPackage _package;
    private readonly DTE2 _dte;
    private readonly IBreakNotificationService _toastNotificationService;
    private readonly IBreakNotificationService _aggressiveNotificationService;
    private readonly IVsActivityLog? _activityLog;

    private DebuggerEvents? _debuggerEvents;
    private readonly Timer _focusPollTimer;
    private bool _isSubscribed;
    private long _lastNonVsForegroundTicksUtc = DateTime.UtcNow.Ticks;
    private DateTimeOffset _lastNotificationAtUtc = DateTimeOffset.MinValue;

    public DebuggerMonitorService(
        BreakpointNotifierPackage package,
        DTE2 dte,
        IBreakNotificationService toastNotificationService,
        IBreakNotificationService aggressiveNotificationService,
        IVsActivityLog? activityLog)
    {
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _dte = dte ?? throw new ArgumentNullException(nameof(dte));
        _toastNotificationService = toastNotificationService ?? throw new ArgumentNullException(nameof(toastNotificationService));
        _aggressiveNotificationService = aggressiveNotificationService ?? throw new ArgumentNullException(nameof(aggressiveNotificationService));
        _activityLog = activityLog;
        _focusPollTimer = new Timer(UpdateFocusSnapshot, null, Timeout.Infinite, Timeout.Infinite);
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
        UpdateFocusSnapshot(null);
        _focusPollTimer.Change((int)FocusPollInterval.TotalMilliseconds, (int)FocusPollInterval.TotalMilliseconds);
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

        _focusPollTimer.Change(Timeout.Infinite, Timeout.Infinite);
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

        GeneralOptions options = GetOptions();
        if (!options.Enabled)
        {
            return;
        }

        bool isVisualStudioForeground = IsVisualStudioForeground();
        if (isVisualStudioForeground && !WasVisualStudioRecentlyInBackground())
        {
            return;
        }

        if (IsDebounced())
        {
            return;
        }

        if (options.AggressiveMode)
        {
            _aggressiveNotificationService.NotifyBreakpointHit();
            return;
        }

        _toastNotificationService.NotifyBreakpointHit();
    }

    internal static bool IsBreakpointReason(dbgEventReason reason)
    {
        return reason == dbgEventReason.dbgEventReasonBreakpoint;
    }

    private GeneralOptions GetOptions()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        try
        {
            return _package.GetGeneralOptions();
        }
        catch (Exception ex)
        {
            LogError($"Failed to read extension options, defaulting to safe values: {ex.Message}");
            return new GeneralOptions
            {
                Enabled = true,
                AggressiveMode = false
            };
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

    private void UpdateFocusSnapshot(object? _)
    {
        if (!IsVisualStudioForeground())
        {
            Interlocked.Exchange(ref _lastNonVsForegroundTicksUtc, DateTime.UtcNow.Ticks);
        }
    }

    private bool WasVisualStudioRecentlyInBackground()
    {
        long lastNonVsForegroundTicksUtc = Interlocked.Read(ref _lastNonVsForegroundTicksUtc);
        var lastNonVsForegroundUtc = new DateTimeOffset(lastNonVsForegroundTicksUtc, TimeSpan.Zero);
        return DateTimeOffset.UtcNow - lastNonVsForegroundUtc <= FocusStealGraceWindow;
    }

    private static bool IsVisualStudioForeground()
    {
        IntPtr foregroundWindow = GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero)
        {
            // If focus cannot be determined, avoid suppressing notifications.
            return false;
        }

        _ = GetWindowThreadProcessId(foregroundWindow, out uint foregroundProcessId);
        if (foregroundProcessId == 0)
        {
            // If focus cannot be determined, avoid suppressing notifications.
            return false;
        }

        return foregroundProcessId == CurrentProcessId;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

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
