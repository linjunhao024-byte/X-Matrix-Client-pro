using System.Diagnostics;
using System.Text;

namespace XMatrix.Desktop.Services;

/// <summary>Outcome of <see cref="CoreProcess.EnsureRunningAsync"/>.</summary>
public sealed class CoreStartResult
{
    /// <summary>The endpoint a caller can connect with; null when no core is up.</summary>
    public CoreEndpoint? Endpoint { get; init; }

    /// <summary>The process this shell started, or null when an existing core was reused.</summary>
    public Process? OwnedProcess { get; init; }

    /// <summary>True when the core was already running and this shell did not start it.</summary>
    public bool Reused { get; init; }

    /// <summary>A human-readable reason when <see cref="Endpoint"/> is null.</summary>
    public string? Message { get; init; }

    public bool Ok => Endpoint is not null;
}

/// <summary>
/// Owns the core process's lifetime from the shell side (issue I-10).
///
/// The shell is what the user starts, so the shell is what must make sure a core
/// exists: it reads <c>core.endpoint</c>, reuses a core whose pid is alive and
/// whose <c>/health</c> answers, and otherwise launches <c>x-matrix.exe --serve</c>
/// as a windowless child with its stdout/stderr appended to a log file. On exit it
/// only stops a core it started itself — a core someone launched by hand keeps
/// running.
/// </summary>
public static class CoreProcess
{
    private const string ExeName = "x-matrix.exe";

    /// <summary>Serialises ensure/shutdown: two callers must never launch two cores.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly object LogLock = new();

    private static Process? _owned;
    private static int _ownedPid;

    /// <summary>Directory holding the endpoint file, the logs and the shell UI state.</summary>
    private static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "com.xmatrix.client");

    /// <summary>Where the child core's stdout and stderr are appended.</summary>
    public static string LogPath => Path.Combine(DataDirectory, "logs", "core.out.log");

    /// <summary>
    /// Make sure a usable core exists, starting one if needed. Returns the endpoint
    /// to connect with, or a message explaining why there is none.
    ///
    /// The reuse test is deliberately two-sided: the pid in the endpoint file must
    /// still be alive *and* <c>/health</c> must answer. A crashed core leaves its
    /// endpoint file behind, and connecting to a dead port is not "connected".
    /// </summary>
    public static async Task<CoreStartResult> EnsureRunningAsync(
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        TimeSpan budget = timeout ?? TimeSpan.FromSeconds(15);

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 1. Our own child from an earlier call is still the best answer.
            if (_owned is { HasExited: false } own)
            {
                CoreEndpoint? ownEndpoint = CoreEndpoint.TryRead();
                if (ownEndpoint is not null
                    && ownEndpoint.Pid == _ownedPid
                    && await HealthyAsync(ownEndpoint, cancellationToken).ConfigureAwait(false))
                {
                    return new CoreStartResult { Endpoint = ownEndpoint, OwnedProcess = own };
                }
            }
            else if (_owned is not null)
            {
                // The child we started in an earlier call has exited (or was never
                // started). Forget it, or the exit path would later claim to have
                // shut down a pid that is not ours any more.
                _owned = null;
                _ownedPid = 0;
            }

            CoreEndpoint? existing = CoreEndpoint.TryRead();
            if (existing is not null && IsPidAlive(existing.Pid))
            {
                // A pid is alive. Give its /health a short, bounded chance so a core
                // that is still warming up is reused instead of duplicated; if the
                // port really does not answer, the task says "port unreachable → start
                // one", so we fall through to LaunchAsync rather than hang the shell.
                // (A recycled pid that belongs to some unrelated process lands here
                // too — without this fallback the shell would refuse to start a core
                // forever.)
                TimeSpan probe = budget < TimeSpan.FromSeconds(5) ? budget : TimeSpan.FromSeconds(5);
                DateTimeOffset deadline = DateTimeOffset.UtcNow + probe;
                while (DateTimeOffset.UtcNow < deadline)
                {
                    if (await HealthyAsync(existing, cancellationToken).ConfigureAwait(false))
                    {
                        AppendLog($"复用已在运行的 core：pid {existing.Pid}，端口 {existing.Port}。");
                        // Not ours: leaving _owned empty is what makes shutdown skip it.
                        _owned = null;
                        _ownedPid = 0;
                        return new CoreStartResult { Endpoint = existing, Reused = true };
                    }
                    if (!IsPidAlive(existing.Pid))
                    {
                        break;
                    }
                    await Task.Delay(200, cancellationToken).ConfigureAwait(false);
                    existing = CoreEndpoint.TryRead() ?? existing;
                }

                if (IsPidAlive(existing.Pid))
                {
                    AppendLog($"pid {existing.Pid} 还在，但 /health 在 {probe.TotalSeconds:0} 秒内不应答"
                              + $"（端口 {existing.Port} 连不上），按任务书改为起一个自己的 core。");
                }
            }

            return await LaunchAsync(budget, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Stop the core this shell started. A reused core is left alone on purpose:
    /// the user (or another shell) started it and expects it to survive ours.
    /// Waits up to five seconds for the endpoint file to disappear, then falls back
    /// to <see cref="Process.Kill()"/> and says so in shell.log.
    /// </summary>
    public static async Task ShutdownOwnedAsync(CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Process? process = _owned;
            int pid = _ownedPid;
            _owned = null;
            _ownedPid = 0;

            if (process is null && pid == 0)
            {
                MainWindow.Log("退出：core 不是本壳起的（或没起过），不关它。");
                return;
            }

            CoreEndpoint? endpoint = CoreEndpoint.TryRead();
            if (endpoint is not null && (pid == 0 || endpoint.Pid == pid))
            {
                try
                {
                    using var client = new CoreClient(endpoint);
                    await client.ShutdownAsync(cancellationToken).ConfigureAwait(false);
                    MainWindow.Log($"退出：已请求自己起的 core（pid {endpoint.Pid}）/shutdown。");
                }
                catch (Exception error)
                {
                    MainWindow.Log($"退出：/shutdown 失败，准备兜底杀掉：{error.GetType().Name}: {error.Message}");
                }
            }

            // /shutdown returns after the accept loop has stopped and the endpoint
            // file is removed, so "endpoint gone" is the honest success signal.
            DateTimeOffset deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(5);
            while (DateTimeOffset.UtcNow < deadline)
            {
                CoreEndpoint? left = CoreEndpoint.TryRead();
                bool gone = left is null || (pid != 0 && left.Pid != pid);
                bool exited = process is null || process.HasExited;
                if (gone && exited)
                {
                    MainWindow.Log($"退出：自己起的 core（pid {pid}）已正常退出。");
                    return;
                }
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }

            if (process is { HasExited: false })
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(2000);
                    MainWindow.Log($"退出：core（pid {pid}）5 秒内没有退出，已 Process.Kill() 兜底。");
                }
                catch (Exception error)
                {
                    MainWindow.Log($"退出：core（pid {pid}）兜底 Kill 失败：{error.GetType().Name}: {error.Message}");
                }
            }
            else
            {
                MainWindow.Log($"退出：core（pid {pid}）进程已不在，但 endpoint 文件还没消失。");
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Is a pid still a live process (as opposed to recycled or gone).</summary>
    public static bool IsPidAlive(int pid)
    {
        if (pid <= 0)
        {
            return false;
        }
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Find <c>x-matrix.exe</c> beside the shell, then up to three parents.</summary>
    private static string? ResolveExe()
    {
        string? directory = AppContext.BaseDirectory;
        for (var depth = 0; depth < 4 && !string.IsNullOrEmpty(directory); depth++)
        {
            string candidate = Path.Combine(directory, ExeName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
            directory = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar));
        }
        return null;
    }

    private static async Task<CoreStartResult> LaunchAsync(TimeSpan budget, CancellationToken cancellationToken)
    {
        string? exe = ResolveExe();
        if (exe is null)
        {
            string message = $"找不到 core 可执行文件 {ExeName}：找过壳所在目录和它的上三级目录。壳没法自己起 core。";
            MainWindow.Log($"启动：{message}");
            AppendLog(message);
            return new CoreStartResult { Message = message };
        }

        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        AppendLog($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} 启动 core：{exe} --serve（壳 pid {Environment.ProcessId}）");

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = "--serve",
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            // UseShellExecute=false + CreateNoWindow is what keeps the console-less
            // core from flashing a black window: .NET turns CreateNoWindow into
            // CREATE_NO_WINDOW (0x08000000) in the CreateProcess flags.
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                AppendLog("out " + e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                AppendLog("err " + e.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Exception error)
        {
            string message = $"core 起不来：启动 {exe} 失败（{error.GetType().Name}: {error.Message}）。日志：{LogPath}";
            MainWindow.Log($"启动：{message}");
            AppendLog(message);
            process.Dispose();
            return new CoreStartResult { Message = message };
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _owned = process;
        _ownedPid = process.Id;
        AppendLog($"core 已拉起来：pid {process.Id}，等它写出 core.endpoint 并让 /health 应答（最多 {budget.TotalSeconds:0} 秒）。");

        DateTimeOffset deadline = DateTimeOffset.UtcNow + budget;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                string message = $"core 起不来：进程启动后立刻退出了（退出码 {process.ExitCode}）。日志：{LogPath}";
                MainWindow.Log($"启动：{message}");
                AppendLog(message);
                _owned = null;
                _ownedPid = 0;
                return new CoreStartResult { Message = message };
            }

            CoreEndpoint? endpoint = CoreEndpoint.TryRead();
            if (endpoint is not null
                && endpoint.Pid == process.Id
                && await HealthyAsync(endpoint, cancellationToken).ConfigureAwait(false))
            {
                AppendLog($"core 就绪：pid {process.Id}，端口 {endpoint.Port}。");
                return new CoreStartResult { Endpoint = endpoint, OwnedProcess = process };
            }

            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        }

        string timeoutMessage =
            $"core 起不来：{budget.TotalSeconds:0} 秒内没有写出 core.endpoint 或 /health 不应答。日志：{LogPath}";
        MainWindow.Log($"启动：{timeoutMessage}");
        AppendLog(timeoutMessage);
        return new CoreStartResult { Message = timeoutMessage };
    }

    /// <summary>One cheap liveness probe with a short local budget.</summary>
    private static async Task<bool> HealthyAsync(CoreEndpoint endpoint, CancellationToken cancellationToken)
    {
        try
        {
            using var local = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            local.CancelAfter(TimeSpan.FromSeconds(3));
            using var client = new CoreClient(endpoint);
            return await client.HealthAsync(local.Token).ConfigureAwait(false);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Append one line to <see cref="LogPath"/>; logging never throws.</summary>
    private static void AppendLog(string line)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(
                    LogPath,
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine,
                    Encoding.UTF8);
            }
        }
        catch
        {
            // A log write must never be the reason the core fails to start.
        }
    }
}
