# Breakpoint Notifier (Visual Studio 2022/2026)

`Breakpoint Notifier` is a VSIX extension that raises a Windows notification when Visual Studio enters break mode because of a breakpoint hit.

## Features

- Breakpoint-only trigger filter (`dbgEventReasonBreakpoint`).
- Native Windows toast notification via a Windows App SDK host process.
- Optional `Aggressive Mode` full-screen topmost alert window.
- Global settings under `Tools > Options > Breakpoint Notifier > General`.

## Build

1. Restore and build:
   - `dotnet restore`
   - `dotnet build BreakpointNotifier.sln`
2. Locate the VSIX in the project output.

## Supported Visual Studio versions

- Visual Studio 2022 (`17.x`)
- Visual Studio 2026 (`18.x`)

## Run in Experimental Instance

- Start debugging the extension project (`F5`) to launch `devenv /rootsuffix Exp`.
- Set a breakpoint in any debug target.
- On breakpoint hit, a toast notification is displayed by default.
- If `Aggressive Mode` is enabled, a full-screen topmost alert is shown instead.

## Notes

- The breakpoint event hook still uses in-proc VSSDK APIs because debugger break events are not yet exposed in the out-of-proc VisualStudio.Extensibility model.
- If the toast host cannot start or Windows App SDK notification APIs are unavailable, the extension logs a non-fatal error in Visual Studio ActivityLog.
