using System;
using System.Drawing;
using System.Windows.Forms;
using BreakpointNotifier.Diagnostics;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace BreakpointNotifier.Services;

internal sealed class AggressiveAlertService : IBreakNotificationService
{
    private const string ActivityLogSource = nameof(BreakpointNotifier);

    private readonly IVsActivityLog? _activityLog;
    private bool _isAlertVisible;

    public AggressiveAlertService(IVsActivityLog? activityLog)
    {
        _activityLog = activityLog;
    }

    public void NotifyBreakpointHit()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        if (_isAlertVisible)
        {
            LogInfo("Aggressive breakpoint alert is already visible.");
            return;
        }

        _isAlertVisible = true;
        try
        {
            LogInfo("Showing aggressive breakpoint alert.");
            using var alertForm = new AggressiveBreakpointAlertForm();
            alertForm.ShowDialog();
            LogInfo("Aggressive breakpoint alert dismissed.");
        }
        catch (Exception ex)
        {
            LogError($"Failed to show aggressive breakpoint alert: {ex.Message}");
        }
        finally
        {
            _isAlertVisible = false;
        }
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

    private sealed class AggressiveBreakpointAlertForm : Form
    {
        private readonly Color _baseColor = Color.FromArgb(180, 0, 0);
        private readonly Color _pulseColor = Color.FromArgb(230, 0, 0);
        private readonly Timer _pulseTimer;
        private bool _pulseState;

        internal AggressiveBreakpointAlertForm()
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = Screen.FromPoint(Cursor.Position).Bounds;
            WindowState = FormWindowState.Maximized;
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            ShowIcon = false;
            ShowInTaskbar = true;
            TopMost = true;
            MinimizeBox = false;
            MaximizeBox = false;
            BackColor = _baseColor;
            ForeColor = Color.White;
            KeyPreview = true;
            Text = "BREAKPOINT HIT";

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 35f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 20f));

            var titleLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White,
                Text = "BREAKPOINT HIT",
                Font = new Font("Segoe UI", 64f, FontStyle.Bold, GraphicsUnit.Point)
            };

            var subtitleLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopCenter,
                ForeColor = Color.White,
                Text = "Execution is paused in Visual Studio.",
                Font = new Font("Segoe UI", 24f, FontStyle.Bold, GraphicsUnit.Point)
            };

            var dismissButton = new Button
            {
                Anchor = AnchorStyles.None,
                Width = 320,
                Height = 74,
                Text = "Dismiss Alert",
                Font = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Point),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(120, 0, 0),
                FlatStyle = FlatStyle.Flat
            };
            dismissButton.FlatAppearance.BorderSize = 0;
            dismissButton.Click += (_, _) => Close();

            var buttonPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };
            buttonPanel.Controls.Add(dismissButton);
            dismissButton.Left = (buttonPanel.Width - dismissButton.Width) / 2;
            dismissButton.Top = (buttonPanel.Height - dismissButton.Height) / 2;
            buttonPanel.Resize += (_, _) =>
            {
                dismissButton.Left = (buttonPanel.Width - dismissButton.Width) / 2;
                dismissButton.Top = (buttonPanel.Height - dismissButton.Height) / 2;
            };

            layout.Controls.Add(titleLabel, 0, 0);
            layout.Controls.Add(subtitleLabel, 0, 1);
            layout.Controls.Add(buttonPanel, 0, 2);
            Controls.Add(layout);

            KeyDown += OnKeyDown;

            _pulseTimer = new Timer
            {
                Interval = 400,
                Enabled = true
            };
            _pulseTimer.Tick += (_, _) =>
            {
                _pulseState = !_pulseState;
                BackColor = _pulseState ? _pulseColor : _baseColor;
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            BringToFront();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pulseTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                Close();
            }
        }
    }
}
