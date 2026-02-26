using System.ComponentModel;
using Microsoft.VisualStudio.Shell;

namespace BreakpointNotifier.Options;

public sealed class GeneralOptions : DialogPage
{
    [Category("General")]
    [DisplayName("Enable breakpoint notifications")]
    [Description("Shows a Windows notification when a breakpoint is hit.")]
    public bool Enabled { get; set; } = true;
}
