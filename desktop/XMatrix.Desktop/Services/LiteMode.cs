using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The Avalonia shell's answer to <c>src-tauri/src/power.rs</c>: ask the OS to
/// trim this process's working set (the pages this process still owns but has
/// not touched lately go back to the standby list and are re-faulted on demand).
///
/// This is <c>EmptyWorkingSet(GetCurrentProcess())</c> only. power.rs also
/// trims the WebView2 child processes and uses the undocumented
/// <c>ProcessMemoryUsageTargetLevel</c>; neither has an equivalent here — the
/// shell has no WebView2 child, and the undocumented API is not something this
/// project wants to call. So the reported numbers are this process only, and
/// they are honest ones measured around the call.
/// </summary>
internal static class LiteMode
{
    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(IntPtr process);

    internal readonly record struct TrimResult(long BeforeMb, long AfterMb, bool Succeeded, int ErrorCode)
    {
        internal long FreedMb => BeforeMb - AfterMb;

        internal string Describe()
        {
            if (!Succeeded)
            {
                return $"工作集收缩失败（Win32 {ErrorCode}：{new Win32Exception(ErrorCode).Message}），当前 {AfterMb} MB。";
            }
            return Loc.F("litemode.workingSet", BeforeMb, AfterMb, FreedMb);
        }
    }

    internal static TrimResult Trim()
    {
        using Process process = Process.GetCurrentProcess();
        long before = ToMb(process.WorkingSet64);
        bool succeeded;
        int error = 0;
        try
        {
            succeeded = EmptyWorkingSet(process.Handle);
            if (!succeeded)
            {
                error = Marshal.GetLastWin32Error();
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            succeeded = false;
            error = -1;
        }
        process.Refresh();
        return new TrimResult(before, ToMb(process.WorkingSet64), succeeded, error);
    }

    private static long ToMb(long bytes) => (long)Math.Round(bytes / 1024.0 / 1024.0);
}