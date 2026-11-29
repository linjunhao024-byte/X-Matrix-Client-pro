using Microsoft.Win32;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The launch-at-login registration owned by the desktop shell.
///
/// <para>
/// This is deliberately the *same* location and value name the core uses
/// (<c>src-tauri/src/autostart.rs</c>: value <c>X-Matrix</c> under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>), so the two never
/// leave two competing entries behind. The value data is the shell executable
/// path wrapped in quotes — the format <c>Run</c> expects for a path that may
/// contain spaces.
/// </para>
/// <para>
/// Reading the registry is <b>not</b> the authoritative answer for the UI: the
/// core's <c>settings/autostart_status</c> route is. The registry read here is
/// only used to report what the shell itself just wrote, and to detect silent
/// failures such as a policy-blocked <c>Run</c> key.
/// </para>
/// </summary>
internal static class AutostartService
{
    /// <summary>Value name shared with the core.</summary>
    internal const string ValueName = "X-Matrix";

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
            error = "非 Windows 系统，未写注册表。";
            return false;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = $@"打不开 HKCU\{RunKeyPath}。";
                return false;
            }

            if (enabled)
            {
                string? executable = CurrentExecutablePath;
                if (string.IsNullOrWhiteSpace(executable))
                {
                    error = "读不到当前 exe 路径，无法写开机自启。";
                    return false;
                }

                // `dotnet run` / `dotnet XMatrix.Desktop.dll` hosts the shell inside
                // dotnet.exe: registering that path would start a bare runtime at
                // logon. Refuse instead of writing a value that cannot work.
                if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                {
                    error = "当前由 dotnet.exe 托管运行（开发启动），未写注册表；请用发布后的 XMatrix.Desktop.exe 保存。";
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
            error = $@"写 HKCU\{RunKeyPath}\{ValueName} 失败：{failure.GetType().Name}: {failure.Message}";
            return false;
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