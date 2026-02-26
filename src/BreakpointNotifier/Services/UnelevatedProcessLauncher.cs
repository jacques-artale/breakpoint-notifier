using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace BreakpointNotifier.Services;

internal static class UnelevatedProcessLauncher
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenAssignPrimary = 0x0001;
    private const uint TokenDuplicate = 0x0002;
    private const uint TokenQuery = 0x0008;
    private const uint TokenAdjustDefault = 0x0080;
    private const uint TokenAdjustSessionId = 0x0100;
    private const uint TokenAllAccess = 0xF01FF;

    private const uint LogonWithProfile = 0x00000001;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateNoWindow = 0x08000000;
    private const int StartfUseShowWindow = 0x00000001;
    private const short SwHide = 0;

    internal static bool TryLaunchViaShell(
        string filePath,
        string arguments,
        string workingDirectory,
        out string errorDetails)
    {
        if (TryLaunchViaExplorerToken(filePath, arguments, workingDirectory, out string tokenLaunchError))
        {
            errorDetails = string.Empty;
            return true;
        }

        if (TryLaunchViaShellApplication(filePath, arguments, workingDirectory, out string shellLaunchError))
        {
            errorDetails = string.Empty;
            return true;
        }

        errorDetails = $"Explorer token launch failed: {tokenLaunchError}{Environment.NewLine}Shell.Application launch failed: {shellLaunchError}";
        return false;
    }

    private static bool TryLaunchViaExplorerToken(
        string filePath,
        string arguments,
        string workingDirectory,
        out string errorDetails)
    {
        IntPtr explorerProcessHandle = IntPtr.Zero;
        IntPtr explorerToken = IntPtr.Zero;
        IntPtr duplicatedToken = IntPtr.Zero;
        PROCESS_INFORMATION processInformation = default;

        try
        {
            Process currentProcess = Process.GetCurrentProcess();
            Process? explorerProcess = Process
                .GetProcessesByName("explorer")
                .FirstOrDefault(process => process.SessionId == currentProcess.SessionId);

            if (explorerProcess is null)
            {
                errorDetails = "No explorer.exe process found in current session.";
                return false;
            }

            explorerProcessHandle = OpenProcess(ProcessQueryLimitedInformation, false, explorerProcess.Id);
            if (explorerProcessHandle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcess(explorer) failed.");
            }

            uint desiredTokenAccess =
                TokenAssignPrimary |
                TokenDuplicate |
                TokenQuery |
                TokenAdjustDefault |
                TokenAdjustSessionId;

            if (!OpenProcessToken(explorerProcessHandle, desiredTokenAccess, out explorerToken))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken(explorer) failed.");
            }

            if (!DuplicateTokenEx(
                    explorerToken,
                    TokenAllAccess,
                    IntPtr.Zero,
                    SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation,
                    TOKEN_TYPE.TokenPrimary,
                    out duplicatedToken))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateTokenEx failed.");
            }

            var startupInfo = new STARTUPINFO();
            startupInfo.cb = Marshal.SizeOf<STARTUPINFO>();
            startupInfo.dwFlags = StartfUseShowWindow;
            startupInfo.wShowWindow = SwHide;

            string commandLine = $"\"{filePath}\" {arguments}";
            if (!CreateProcessWithTokenW(
                    duplicatedToken,
                    LogonWithProfile,
                    filePath,
                    commandLine,
                    CreateUnicodeEnvironment | CreateNoWindow,
                    IntPtr.Zero,
                    workingDirectory,
                    ref startupInfo,
                    out processInformation))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessWithTokenW failed.");
            }

            errorDetails = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            errorDetails = ex.ToString();
            return false;
        }
        finally
        {
            if (processInformation.hThread != IntPtr.Zero)
            {
                CloseHandle(processInformation.hThread);
            }

            if (processInformation.hProcess != IntPtr.Zero)
            {
                CloseHandle(processInformation.hProcess);
            }

            if (duplicatedToken != IntPtr.Zero)
            {
                CloseHandle(duplicatedToken);
            }

            if (explorerToken != IntPtr.Zero)
            {
                CloseHandle(explorerToken);
            }

            if (explorerProcessHandle != IntPtr.Zero)
            {
                CloseHandle(explorerProcessHandle);
            }
        }
    }

    private static bool TryLaunchViaShellApplication(
        string filePath,
        string arguments,
        string workingDirectory,
        out string errorDetails)
    {
        object? shellObject = null;
        try
        {
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
            {
                errorDetails = "Shell.Application ProgID was not found.";
                return false;
            }

            shellObject = Activator.CreateInstance(shellType);
            if (shellObject is null)
            {
                errorDetails = "Failed to create Shell.Application COM object.";
                return false;
            }

            shellType.InvokeMember(
                "ShellExecute",
                BindingFlags.InvokeMethod,
                binder: null,
                target: shellObject,
                args: new object?[] { filePath, arguments, workingDirectory, "open", 0 });

            errorDetails = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            errorDetails = ex.ToString();
            return false;
        }
        finally
        {
            if (shellObject is not null && Marshal.IsComObject(shellObject))
            {
                Marshal.FinalReleaseComObject(shellObject);
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, int processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        IntPtr existingTokenHandle,
        uint desiredAccess,
        IntPtr tokenAttributes,
        SECURITY_IMPERSONATION_LEVEL impersonationLevel,
        TOKEN_TYPE tokenType,
        out IntPtr newTokenHandle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessWithTokenW(
        IntPtr token,
        uint logonFlags,
        string applicationName,
        string commandLine,
        uint creationFlags,
        IntPtr environment,
        string currentDirectory,
        ref STARTUPINFO startupInfo,
        out PROCESS_INFORMATION processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private enum TOKEN_TYPE
    {
        TokenPrimary = 1
    }

    private enum SECURITY_IMPERSONATION_LEVEL
    {
        SecurityImpersonation = 2
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }
}
