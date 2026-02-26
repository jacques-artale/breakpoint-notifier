using System;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace BreakpointNotifier.ToastHost;

internal static class Program
{
    private const string DefaultTitle = "Breakpoint hit";
    private const string DefaultMessage = "Execution paused at a breakpoint in Visual Studio.";
    private static readonly string HostLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BreakpointNotifier",
        "toasthost.log");

    [STAThread]
    private static int Main(string[] args)
    {
        ToastRequest request = ToastRequest.FromArgs(args);
        Log("Toast host started.");
        LogRuntimeContext();

        try
        {
            Log($"AppNotification setting: {AppNotificationManager.Default.Setting}");
            AppNotificationManager.Default.Register();
            Log("AppNotificationManager.Register succeeded.");

            var notification = new AppNotificationBuilder()
                .AddText(request.Title)
                .AddText(request.Message)
                .BuildNotification();

            AppNotificationManager.Default.Show(notification);
            Log("AppNotificationManager.Show succeeded.");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"Unhandled exception: {ex}");
            try
            {
                Console.Error.WriteLine(ex.ToString());
            }
            catch
            {
                // Ignore diagnostics failures.
            }

            return ex.HResult != 0 ? ex.HResult : 1;
        }
        finally
        {
            try
            {
                AppNotificationManager.Default.Unregister();
                Log("AppNotificationManager.Unregister succeeded.");
            }
            catch
            {
                // Ignore clean-up errors for short-lived helper process.
            }
        }
    }

    private static void Log(string message)
    {
        try
        {
            string? directory = Path.GetDirectoryName(HostLogPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(HostLogPath, $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Never fail notification flow due to diagnostics.
        }
    }

    private static void LogRuntimeContext()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            bool isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            Log($"Context: user='{identity.Name}', isAdmin={isAdmin}, processId={Environment.ProcessId}, exe='{Environment.ProcessPath}'.");
        }
        catch
        {
            // Ignore context diagnostics failures.
        }
    }

    private readonly record struct ToastRequest(string Title, string Message)
    {
        public static ToastRequest FromArgs(string[] args)
        {
            string title = DefaultTitle;
            string message = DefaultMessage;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--title-b64" when i + 1 < args.Length:
                        title = DecodeBase64(args[++i], DefaultTitle);
                        break;
                    case "--message-b64" when i + 1 < args.Length:
                        message = DecodeBase64(args[++i], DefaultMessage);
                        break;
                }
            }

            return new ToastRequest(title, message);
        }

        private static string DecodeBase64(string value, string fallback)
        {
            try
            {
                byte[] bytes = Convert.FromBase64String(value);
                string decoded = Encoding.UTF8.GetString(bytes);
                return string.IsNullOrWhiteSpace(decoded) ? fallback : decoded;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
