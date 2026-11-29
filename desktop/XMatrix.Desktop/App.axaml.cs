using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop;

public partial class App : Application
{
    /// <summary>
    /// Strong reference to the shell window. With <c>start_minimized</c> the window
    /// is never shown, and nothing else would keep a hidden Avalonia window alive;
    /// holding it here both prevents collection and gives the tray a stable target.
    /// </summary>
    private MainWindow? _window;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The tray owns the process lifetime: hiding the window (or launching
            // straight to the tray) must not end the application.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            (bool startMinimized, bool liteMode) = ReadStartupFlags();

            var window = new MainWindow();
            _window = window;

            // lite_mode has to be in force before the shell is initialised: the
            // heartbeat StartTrayHeartbeat would create is exactly the periodic
            // work lite mode promises not to do, so it must never be built.
            if (liteMode)
            {
                MainWindow.Log("启动：lite_mode=true，不建立托盘心跳与页面定时刷新。");
                window.ApplyLiteMode(true);
            }

            // Tray first: even a window that never becomes visible needs a way to
            // be brought back, and its menu must exist before the user can click it.
            window.InitializeShell();

            // Third exit path (besides the tray's 退出 and close_to_tray=false's X):
            // anything that asks the lifetime to shut down — an OS session end, a
            // future caller — goes through the same core-aware exit. The handler
            // cancels the immediate shutdown and lets ExitApplicationAsync do the
            // /shutdown first; when it finally calls desktop.Shutdown() the
            // IsExiting flag lets that second request through.
            desktop.ShutdownRequested += (_, shutdown) =>
            {
                if (_window is null || _window.IsExiting)
                {
                    return;
                }
                shutdown.Cancel = true;
                _ = _window.ExitApplicationAsync();
            };

            if (startMinimized)
            {
                MainWindow.Log("启动：start_minimized=true，不显示主窗口，只留托盘。");
                _ = window.RefreshWhileHiddenAsync();
            }
            else
            {
                window.Show();
            }

            // The single-instance waiter turns a wake-up signal from a second copy
            // into "restore and front the existing window" on the UI thread.
            Program.Instance?.Listen(() =>
            {
                MainWindow.Log("第二实例唤醒：把已有窗口叫到前台。");
                window.RestoreFromTray();
            });
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Read the two startup flags out of the core's settings in one round trip
    /// before the window is shown: <c>start_minimized</c> and <c>lite_mode</c>.
    /// Runs off the UI thread with a bounded wait, so a slow or missing core
    /// cannot stall startup: no endpoint, an error or a timeout all mean the safe
    /// defaults — show the window, no lite mode.
    /// </summary>
    private static (bool StartMinimized, bool LiteMode) ReadStartupFlags()
    {
        try
        {
            CoreEndpoint? endpoint = CoreEndpoint.TryRead();
            if (endpoint is null)
            {
                return (false, false);
            }

            var read = Task.Run(async () =>
            {
                using var client = new CoreClient(endpoint);
                return await client.GetSettingsAsync().ConfigureAwait(false);
            });

            if (!read.Wait(TimeSpan.FromSeconds(3)))
            {
                MainWindow.Log("启动：读取设置超时，按 start_minimized=false、lite_mode=false 处理。");
                return (false, false);
            }

            return (
                SettingsDocument.Flag(read.Result, "start_minimized", fallback: false),
                SettingsDocument.Flag(read.Result, "lite_mode", fallback: false));
        }
        catch (Exception failure)
        {
            MainWindow.Log($"启动：读取启动设置失败，按 start_minimized=false、lite_mode=false 处理：{failure.GetType().Name}: {failure.Message}");
            return (false, false);
        }
    }
}