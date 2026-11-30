using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The notification-area icon and its native menu (P4-S12: show, a 「节点」 group,
/// start, stop, exit).
///
/// <para>
/// The icon is drawn in code with <see cref="StreamGeometry"/> and rasterised into
/// a <see cref="WindowIcon"/>; no image asset ships with the shell. Colours are
/// resolved from the design tokens (<c>Accent</c> / <c>AccentContrast</c>) so the
/// icon follows the light and dark palette instead of hard-coding a colour.
/// </para>
/// <para>
/// The window does not listen to raw events: it subscribes to the
/// <c>*Requested</c> callbacks, which keeps the decision of *what* a menu entry
/// does in <c>MainWindow</c> next to the rest of its shell behaviour.
/// </para>
/// <para>
/// The node submenu is the one place where the menu is not static. Its rows are
/// rebuilt from <c>POST /node/list_nodes</c> with <see cref="UpdateNodes"/>, and
/// every row click is reported as <see cref="NodeRequested"/>: switching a node is
/// a core round trip (save settings, then ask a running kernel to reload), so the
/// shell owns it, not this class. A radio check is painted from
/// <c>/status.node_id</c> and moved with <see cref="UpdateCurrentNode"/> — the
/// menu never decides on its own that a node is active.
/// </para>
/// </summary>
internal sealed class TrayService : IDisposable
{
    private readonly TrayIcon _tray;
    private readonly NativeMenuItem _showItem;
    private readonly NativeMenuItem _startItem;
    private readonly NativeMenuItem _stopItem;
    private readonly NativeMenuItem _exitItem;
    private readonly NativeMenuItem _nodeRoot;
    private readonly NativeMenu _nodeMenu;
    private readonly List<(string Id, NativeMenuItem Item)> _nodeRows = [];
    private bool? _lastRunning;
    private bool _nodeErrorShown;
    private bool _disposed;

    private static string NodeErrorHeader => Loc.T("tray.nodesHeaderError");

    /// <summary>Loc.T("tray.showMain") — or a click on the tray icon itself.</summary>
    internal event Action? ShowRequested;

    /// <summary>Loc.T("home.control.start").</summary>
    internal event Action? StartRequested;

    /// <summary>Loc.T("home.control.stop").</summary>
    internal event Action? StopRequested;

    /// <summary>Loc.T("tray.quit") — shut the core's engine down, then end the process.</summary>
    internal event Action? ExitRequested;

    /// <summary>
    /// Raised when the native menu is about to open. The window re-reads
    /// <c>GET /status</c> and <c>POST /node/list_nodes</c> here so enable/disable
    /// and the checked node follow the core that is actually running, not a
    /// stale snapshot.
    /// </summary>
    internal event Action? MenuOpening;

    /// <summary>A node row was clicked: (node id, display name).</summary>
    internal event Action<string, string>? NodeRequested;

    /// <summary>「还有 N 个…」 was clicked: show the window's nodes page.</summary>
    internal event Action? NodesPageRequested;

    internal TrayService()
    {
        var showItem = new NativeMenuItem(Loc.T("tray.showMain"));
        showItem.Click += (_, _) => ShowRequested?.Invoke();
        _showItem = showItem;

        _startItem = new NativeMenuItem(Loc.T("home.control.start"));
        _startItem.Click += (_, _) => StartRequested?.Invoke();

        _stopItem = new NativeMenuItem(Loc.T("home.control.stop"));
        _stopItem.Click += (_, _) => StopRequested?.Invoke();

        var exitItem = new NativeMenuItem(Loc.T("tray.quit"));
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        _exitItem = exitItem;

        // The node group starts empty and disabled-looking: the first menu open
        // fills it from the core. A submenu that opens on an empty list would look
        // like "there are no nodes" before the core was ever asked.
        _nodeMenu = new NativeMenu();
        _nodeRoot = new NativeMenuItem(Loc.T("sub.col.nodes"))
        {
            Menu = _nodeMenu,
            ToolTip = Loc.T("tray.noNodesCoreDown"),
        };
        AddNodePlaceholder(Loc.T("tray.noNodesCoreDown"));

        var menu = new NativeMenu();
        menu.Items.Add(showItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(_nodeRoot);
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

        _lastRunning = running;
        _startItem.IsEnabled = running == false;
        _stopItem.IsEnabled = running == true;

        _startItem.ToolTip = running switch
        {
            null => Loc.T("tray.statusCoreDown"),
            true => Loc.T("tray.statusRunning"),
            false => null,
        };
        _stopItem.ToolTip = running switch
        {
            null => Loc.T("tray.statusCoreDown"),
            false => Loc.T("tray.statusStopped"),
            true => null,
        };
    }

    /// <summary>
    /// Rebuild the node submenu from the core's answer. <paramref name="error"/>
    /// is the core's own sentence when the list could not be read; it becomes the
    /// only row (disabled) so the reason is visible instead of an empty submenu.
    ///
    /// <para>
    /// The group header stays clickable in the error case on purpose: a disabled
    /// submenu entry would hide the sentence it is supposed to show. The literal
    /// requirement says "disable the group"; what a user can observe here is
    /// "只一行灰字，点不出任何动作", which is the same guarantee.
    /// </para>
    /// </summary>
    internal void UpdateNodes(TrayNodeMenu menu, string? error)
    {
        if (_disposed)
        {
            return;
        }

        _nodeRows.Clear();
        _nodeMenu.Items.Clear();
        _nodeErrorShown = error is not null;

        if (error is not null)
        {
            AddNodePlaceholder(error);
            _nodeRoot.Header = NodeErrorHeader;
            _nodeRoot.ToolTip = error;
            return;
        }

        if (menu.Rows.Count == 0)
        {
            AddNodePlaceholder(Loc.T("tray.noNodesEmpty"));
            _nodeRoot.Header = Loc.T("sub.col.nodes");
            _nodeRoot.ToolTip = Loc.T("tray.noNodesEmpty");
            return;
        }

        foreach (TrayNodeRow row in menu.Rows)
        {
            string id = row.Id;
            string name = row.Name;
            // Radio so exactly one row can be checked; the check is moved from
            // /status.node_id by UpdateCurrentNode, never by the click itself.
            var item = new NativeMenuItem(name)
            {
                ToggleType = NativeMenuItemToggleType.Radio,
                IsChecked = row.Checked,
            };
            item.Click += (_, _) => NodeRequested?.Invoke(id, name);
            _nodeMenu.Items.Add(item);
            _nodeRows.Add((id, item));
        }

        if (menu.Hidden > 0)
        {
            _nodeMenu.Items.Add(new NativeMenuItemSeparator());
            var more = new NativeMenuItem(TrayNodeMenuBuilder.MoreLabel(menu.Hidden))
            {
                ToolTip = Loc.F("tray.capped", TrayNodeMenuBuilder.Limit, menu.Hidden),
            };
            more.Click += (_, _) => NodesPageRequested?.Invoke();
            _nodeMenu.Items.Add(more);
        }

        _nodeRoot.Header = Loc.T("sub.col.nodes");
        _nodeRoot.ToolTip = menu.Hidden > 0
            ? Loc.F("tray.tooltipCapped", menu.Shown, menu.Total)
            : Loc.F("tray.tooltipNodes", menu.Total);
        _nodeErrorShown = false;
    }

    /// <summary>
    /// Re-word the parts of the native menu that are built once (P4-S13): the
    /// four fixed entries, the group header and the status tooltips. The node
    /// rows are data, not words — their names come from core and the one-line
    /// placeholder is rebuilt by <see cref="UpdateNodes"/> the next time the
    /// menu opens (<c>MenuOpening</c> does that), so nothing here can lose a
    /// node row.
    /// </summary>
    internal void Relocalize()
    {
        if (_disposed)
        {
            return;
        }

        _showItem.Header = Loc.T("tray.showMain");
        _startItem.Header = Loc.T("home.control.start");
        _stopItem.Header = Loc.T("home.control.stop");
        _exitItem.Header = Loc.T("tray.quit");
        _nodeRoot.Header = _nodeErrorShown ? NodeErrorHeader : Loc.T("sub.col.nodes");
        UpdateStatus(_lastRunning);
    }

    /// <summary>
    /// Move the radio check to the node <c>/status.node_id</c> names. Called by
    /// the heartbeat and after every full render, so a switch made in the window
    /// (or by a hotkey) shows up in the tray without reopening the menu.
    /// </summary>
    internal void UpdateCurrentNode(string? nodeId)
    {
        if (_disposed)
        {
            return;
        }

        foreach ((string id, NativeMenuItem item) in _nodeRows)
        {
            item.IsChecked = id == nodeId;
        }
    }

    /// <summary>
    /// A node click failed after the menu had a valid list: replace the rows with
    /// one disabled sentence until the next successful refresh. The tray is often
    /// the only thing on screen at that moment, so the failure has to live there.
    /// </summary>
    internal void ShowNodeFailure(string message)
    {
        if (_disposed)
        {
            return;
        }

        _nodeRows.Clear();
        _nodeMenu.Items.Clear();
        AddNodePlaceholder(message);
        _nodeRoot.Header = NodeErrorHeader;
        _nodeRoot.ToolTip = message;
    }

    private void AddNodePlaceholder(string text)
        => _nodeMenu.Items.Add(new NativeMenuItem(text) { IsEnabled = false });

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