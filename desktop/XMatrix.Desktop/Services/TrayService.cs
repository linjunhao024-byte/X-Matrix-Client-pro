using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The notification-area icon and its four-entry native menu.
///
/// <para>
/// The icon is drawn in code with <see cref="StreamGeometry"/> and rasterised into
/// a <see cref="WindowIcon"/>; no image asset ships with the shell. Colours are
/// resolved from the design tokens (<c>Accent</c> / <c>AccentContrast</c>) so the
/// icon follows the light and dark palette instead of hard-coding a colour.
/// </para>
/// <para>
/// The window does not listen to raw events: it subscribes to the four
/// <c>*Requested</c> callbacks, which keeps the decision of *what* a menu entry
/// does in <c>MainWindow</c> next to the rest of its shell behaviour.
/// </para>
/// </summary>
internal sealed class TrayService : IDisposable
{
    private readonly TrayIcon _tray;
    private readonly NativeMenuItem _startItem;
    private readonly NativeMenuItem _stopItem;
    private bool _disposed;

    /// <summary>"显示主窗口" — or a click on the tray icon itself.</summary>
    internal event Action? ShowRequested;

    /// <summary>"启动内核".</summary>
    internal event Action? StartRequested;

    /// <summary>"停止内核".</summary>
    internal event Action? StopRequested;

    /// <summary>"退出" — shut the core's engine down, then end the process.</summary>
    internal event Action? ExitRequested;

    /// <summary>
    /// Raised when the native menu is about to open. The window re-reads
    /// <c>GET /status</c> here so enable/disable follows the engine that is
    /// actually running, not a stale snapshot.
    /// </summary>
    internal event Action? MenuOpening;

    internal TrayService()
    {
        var showItem = new NativeMenuItem("显示主窗口");
        showItem.Click += (_, _) => ShowRequested?.Invoke();

        _startItem = new NativeMenuItem("启动内核");
        _startItem.Click += (_, _) => StartRequested?.Invoke();

        _stopItem = new NativeMenuItem("停止内核");
        _stopItem.Click += (_, _) => StopRequested?.Invoke();

        var exitItem = new NativeMenuItem("退出");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        var menu = new NativeMenu();
        menu.Items.Add(showItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(_startItem);
        menu.Items.Add(_stopItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);
        menu.Opening += (_, _) => MenuOpening?.Invoke();

        _tray = new TrayIcon
        {
            ToolTipText = "X-Matrix",
            Menu = menu,
            Icon = BuildIcon(),
        };

        // Avalonia 11.3 exposes a single Clicked event (no DoubleClicked): a plain
        // click on the icon is treated as "bring the window forward", which is the
        // usual expectation and also covers the double-click gesture.
        _tray.Clicked += (_, _) => ShowRequested?.Invoke();
        _tray.IsVisible = true;

        UpdateStatus(null);
    }

    /// <summary>
    /// Reflect the engine state reported by the core. <c>true</c>/<c>false</c> come
    /// from a successful <c>/status</c> read; <c>null</c> means the core could not
    /// be reached, so both engine entries stay unavailable instead of offering an
    /// action that would fail.
    /// </summary>
    internal void UpdateStatus(bool? running)
    {
        if (_disposed)
        {
            return;
        }

        _startItem.IsEnabled = running == false;
        _stopItem.IsEnabled = running == true;

        _startItem.ToolTip = running switch
        {
            null => "core 未连接，读不到运行状态",
            true => "内核已在运行",
            false => null,
        };
        _stopItem.ToolTip = running switch
        {
            null => "core 未连接，读不到运行状态",
            false => "内核未在运行",
            true => null,
        };
    }

    private static WindowIcon? BuildIcon()
    {
        try
        {
            IBrush accent = ResolveBrush("Accent", Color.FromRgb(0x5B, 0x5B, 0xD6));
            IBrush contrast = ResolveBrush("AccentContrast", Colors.White);

            var canvas = new Canvas
            {
                Width = 32,
                Height = 32,
                Background = Brushes.Transparent,
            };

            canvas.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                // Rounded square: the tray silhouette at 16×16 and 32×32 alike.
                Data = StreamGeometry.Parse(
                    "M8,2 H24 A6,6 0 0 1 30,8 V24 A6,6 0 0 1 24,30 H8 A6,6 0 0 1 2,24 V8 A6,6 0 0 1 8,2 Z"),
                Fill = accent,
            });

            canvas.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                // The "X" of X-Matrix.
                Data = StreamGeometry.Parse("M11,11 L21,21 M21,11 L11,21"),
                Stroke = contrast,
                StrokeThickness = 3.2,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
            });

            var size = new Size(32, 32);
            canvas.Measure(size);
            canvas.Arrange(new Rect(size));

            var bitmap = new RenderTargetBitmap(new PixelSize(32, 32), new Vector(96, 96));
            bitmap.Render(canvas);

            using var stream = new MemoryStream();
            bitmap.Save(stream);
            stream.Position = 0;
            return new WindowIcon(stream);
        }
        catch (Exception failure)
        {
            // A missing icon must not take the process down; the menu still works.
            MainWindow.Log($"托盘图标生成失败：{failure.GetType().Name}: {failure.Message}");
            return null;
        }
    }

    private static IBrush ResolveBrush(string key, Color fallback)
    {
        if (Application.Current is { } application
            && application.TryFindResource(key, out object? value)
            && value is IBrush brush)
        {
            return brush;
        }

        return new SolidColorBrush(fallback);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tray.IsVisible = false;
        _tray.Dispose();
    }
}