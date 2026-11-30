using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop;

internal static class Program
{
    /// <summary>
    /// The single-instance guard, alive for the whole process lifetime. Ownership of
    /// the named mutex is what decides whether this copy gets to create a window.
    /// </summary>
    internal static SingleInstance? Instance { get; private set; }

    // Avalonia requires an STA thread before any control is created.
    [STAThread]
    public static void Main(string[] args)
    {
        // Developer switch (no UI, no core, no files): dump a QR matrix as 0/1 rows
        // and exit. Used to diff the self-contained encoder against a reference.
        // It runs before anything else so it never touches the mutex or the core.
        if (TryQrDump(args))
        {
            return;
        }

        // "以管理员身份重启" hands over to a new elevated copy and leaves: the
        // new copy must not bounce off the single-instance guard, and it must not
        // come up before the old one has released the mutex (and, if it owned the
        // core, stopped it). So the handover is two steps: wait for the old pid,
        // then retry the mutex for a little while instead of giving up at once.
        int handoverPid = ParseRelaunchWait(args);
        if (handoverPid > 0)
        {
            WaitForExit(handoverPid, TimeSpan.FromSeconds(20));
        }

        if (!TryAcquire(handoverPid > 0, out SingleInstance? instance))
        {
            // Another copy already owns the mutex. Wake it, then leave without
            // building any UI — a second window must never appear.
            SingleInstance.SignalExisting();
            return;
        }

        Instance = instance;
        try
        {
            // The shell owns the core's lifetime (I-10). Bring the core up before
            // any UI decides anything: start_minimized comes from the core's
            // settings, and the first refresh needs an endpoint. A failure is not
            // fatal — the window still opens and says why the core is missing.
            CoreStartResult core;
            try
            {
                core = CoreProcess.EnsureRunningAsync().GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                MainWindow.Log($"启动：拉起 core 时抛异常：{error.GetType().Name}: {error.Message}");
                core = new CoreStartResult { Message = Loc.F("core.err.failedWithLog", error.Message, CoreProcess.LogPath) };
            }

            if (core.Endpoint is { } endpoint)
            {
                MainWindow.Log(core.Reused
                    ? $"启动：复用已在运行的 core（pid {endpoint.Pid}，端口 {endpoint.Port}）。"
                    : $"启动：已起 core（pid {endpoint.Pid}，端口 {endpoint.Port}）。");
            }
            else
            {
                MainWindow.Log($"启动：core 不可用，界面会显示原因：{core.Message}");
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            Instance?.Dispose();
            Instance = null;
        }
    }

    /// <summary>Read <c>--relaunch-wait=&lt;pid&gt;</c> from the command line (0 = absent).</summary>
    private static int ParseRelaunchWait(string[] args)
    {
        const string prefix = "--relaunch-wait=";
        foreach (string argument in args)
        {
            if (argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(argument.AsSpan(prefix.Length), out int pid)
                && pid > 0)
            {
                return pid;
            }
        }
        return 0;
    }

    /// <summary>Wait (bounded) until the handing-over process is gone.</summary>
    private static void WaitForExit(int pid, TimeSpan timeout)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                MainWindow.Log($"启动：等旧进程（pid {pid}）退出超时 {timeout.TotalSeconds:0} 秒，照常继续。");
            }
        }
        catch (ArgumentException)
        {
            // Already gone — the common case for a UAC handover.
        }
        catch (Exception error)
        {
            MainWindow.Log($"启动：等旧进程（pid {pid}）退出失败：{error.GetType().Name}: {error.Message}");
        }
    }

    /// <summary>
    /// Take the mutex. After a handover the old copy may still be releasing it, so
    /// retry briefly; a normal launch keeps the old single-shot behaviour.
    /// </summary>
    private static bool TryAcquire(bool retry, out SingleInstance? instance)
    {
        if (!retry)
        {
            return SingleInstance.TryAcquire(out instance);
        }

        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (SingleInstance.TryAcquire(out instance))
            {
                return true;
            }
            Thread.Sleep(100);
        }
        instance = null;
        return false;
    }

    /// <summary>
    /// Implements the <c>--qr-dump "&lt;text&gt;"</c> developer switch. Returns false when the
    /// switch is absent (normal launch). When present it prints the encoder's module
    /// matrix (no quiet zone), one row of 0/1 per line, then returns true so Main
    /// exits with the process exit code set to 0. It builds no window, starts no
    /// core and writes no file.
    /// </summary>
    private static bool TryQrDump(string[] args)
    {
        int index = Array.IndexOf(args, "--qr-dump");
        if (index < 0)
        {
            return false;
        }

        // A WinExe has no console of its own. When output is redirected (as in the
        // automated diff) Console.Out already targets that handle; otherwise attach
        // to the parent console so an interactive run is not silent. Best effort.
        if (!Console.IsOutputRedirected)
        {
            TryAttachConsole();
        }

        if (index + 1 >= args.Length)
        {
            Console.Error.WriteLine("--qr-dump 需要一个文本参数。");
            Environment.ExitCode = 2;
            return true;
        }

        QrCode.QrMatrix matrix;
        try
        {
            matrix = QrCode.Encode(args[index + 1]);
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            Environment.ExitCode = 1;
            return true;
        }

        var builder = new StringBuilder(matrix.Size * (matrix.Size + 1));
        for (int row = 0; row < matrix.Size; row++)
        {
            for (int column = 0; column < matrix.Size; column++)
            {
                builder.Append(matrix.Modules[row, column] ? '1' : '0');
            }
            builder.Append('\n');
        }

        Console.Out.Write(builder.ToString());
        Console.Out.Flush();
        Environment.ExitCode = 0;
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    private static void TryAttachConsole()
    {
        try
        {
            AttachConsole(-1); // ATTACH_PARENT_PROCESS
        }
        catch
        {
            // No console to attach to; redirected output still works.
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
