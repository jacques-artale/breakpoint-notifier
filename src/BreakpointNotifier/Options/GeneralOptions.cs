using System.ComponentModel;
using Microsoft.VisualStudio.Shell;

namespace BreakpointNotifier.Options;

public sealed class GeneralOptions : DialogPage
{
    [Category("General")]
    [DisplayName("Enable breakpoint notifications")]
    [Description("Shows a Windows notification when a breakpoint is hit.")]
    public bool Enabled { get; set; } = true;

    [Category("General")]
    [DisplayName("Aggressive Mode")]
    [Description("Shows a full-screen, topmost breakpoint alert window that must be dismissed manually.")]
    public bool AggressiveMode { get; set; }
}
