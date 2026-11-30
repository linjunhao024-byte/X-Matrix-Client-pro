using Microsoft.Win32;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The launch-at-login registration owned by the desktop shell.
///
/// <para>
/// The shell registers its own value name, <c>X-Matrix Desktop</c>, under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>. The Tauri build
/// keeps the plain <c>X-Matrix</c> value; the two names are deliberately
/// different so neither build can read, overwrite or delete the other's entry
/// when both are installed during the rewrite. This class only ever touches
/// <see cref="ValueName"/>.
/// </para>
/// <para>
/// The value data is the shell executable path wrapped in quotes — the format
/// <c>Run</c> expects for a path that may contain spaces.
/// </para>
/// <para>
/// The UI reads <see cref="ReadEnabled"/> (this build's own value), never the
/// core's <c>settings/autostart_status</c> route: that route reports the
/// <c>X-Matrix</c> value, which belongs to a different program.
/// </para>
/// </summary>
internal static class AutostartService
{
    /// <summary>Value name owned by this shell; the Tauri build owns <c>X-Matrix</c>.</summary>
    internal const string ValueName = "X-Matrix Desktop";

    /// <summary>Per-user Run key; no elevation required.</summary>
    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// The exact command line stored in the Run value: the full executable path
    /// wrapped in double quotes, e.g. <c>"D:\X-Matrix\XMatrix.Desktop.exe"</c>.
    /// </summary>
    internal static string CommandLine(string executablePath) => "\"" + executablePath + "\"";

    /// <summary>
    /// Path of the executable that is currently running. For a published desktop
    /// build this is <c>XMatrix.Desktop.exe</c>; it is what autostart must launch.
    /// </summary>
    internal static string? CurrentExecutablePath =>
        Environment.ProcessPath is { Length: > 0 } path && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? path
            : System.Reflection.Assembly.GetEntryAssembly()?.Location;

    /// <summary>
    /// Create or delete the Run value. Returns false with a printable reason when
    /// the key could not be written (missing permissions, policy, non-Windows).
    /// </summary>
    internal static bool TrySetEnabled(bool enabled, out string error)
    {
        error = string.Empty;
        if (!OperatingSystem.IsWindows())
        {
            error = Loc.T("settings.autostart.notWindows");
            return false;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = Loc.F("settings.autostart.openFailed", RunKeyPath);
                return false;
            }

            if (enabled)
            {
                string? executable = CurrentExecutablePath;
                if (string.IsNullOrWhiteSpace(executable))
                {
                    error = Loc.T("settings.autostart.noExePath");
                    return false;
                }

                // `dotnet run` / `dotnet XMatrix.Desktop.dll` hosts the shell inside
                // dotnet.exe: registering that path would start a bare runtime at
                // logon. Refuse instead of writing a value that cannot work.
                if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                {
                    error = Loc.T("settings.autostart.devRun");
                    return false;
                }

                key.SetValue(ValueName, CommandLine(executable), RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception failure) when (
            failure is UnauthorizedAccessException
                or System.Security.SecurityException
                or IOException
                or ObjectDisposedException)
        {
            error = Loc.F("settings.autostart.writeFailed", RunKeyPath, ValueName, failure.GetType().Name, failure.Message);
            return false;
        }
    }

    /// <summary>
    /// Whether this shell's own value is registered: <c>true</c> / <c>false</c>,
    /// or <c>null</c> when the registry could not be read. This is the switch
    /// state the settings page shows — it never looks at the core's value.
    /// </summary>
    internal static bool? ReadEnabled()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            if (key is null)
            {
                // No Run key at all means nothing is registered — that is a
                // real "off", not an unreadable state.
                return false;
            }
            return key.GetValue(ValueName) is not null;
        }
        catch (Exception failure) when (
            failure is UnauthorizedAccessException
                or System.Security.SecurityException
                or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the Run key currently holds, or null when it could not be read.
    /// An empty string means the value exists but carries no command line.
    /// </summary>
    internal static string? ReadValue()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception failure) when (
            failure is UnauthorizedAccessException
                or System.Security.SecurityException
                or IOException)
        {
            return null;
        }
    }
}