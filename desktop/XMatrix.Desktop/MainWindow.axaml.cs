using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;
using XMatrix.Desktop.Views;

namespace XMatrix.Desktop;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<NodeItem> _nodes = [];
    private readonly ObservableCollection<SubscriptionItem> _subscriptions = [];
    private readonly ObservableCollection<ProfileItem> _profiles = [];
    private readonly ObservableCollection<RoutingRule> _rules = [];
    private readonly ObservableCollection<RuleSet> _ruleSets = [];
    private readonly ObservableCollection<GeoAsset> _geoAssets = [];
    private readonly ObservableCollection<GroupRow> _groupRows = [];
    private readonly Dictionary<string, Control> _pages = [];
    private IReadOnlyList<ProxyGroup> _groups = [];
    private TrafficSample? _trafficSample;
    private IReadOnlyList<TrafficPoint> _trafficHistory = [];
    private Button[] _navButtons = [];
    private HomeView _homeView = null!;
    private NodesView _nodesView = null!;
    private SubscriptionsView _subscriptionsView = null!;
    private ProfilesView _profilesView = null!;
    private RoutingView _routingView = null!;
    private RuleSetsView _ruleSetsView = null!;
    private GroupsView _groupsView = null!;
    private TrafficPage _trafficView = null!;
    private LogsView _logsView = null!;
    private SettingsView _settingsView = null!;
    private AboutView _aboutView = null!;
    private CoreClient? _client;
    private CoreStatus? _status;
    private string? _mode;
    // Registry truth from /sysproxy/system_proxy_status, kept apart from
    // _status.Proxy because only this answer knows the PAC URL and whether a
    // restore snapshot exists.
    private SystemProxyInfo? _proxy;
    // The core's own sentence when the registry could not be read; shown next to
    // the button instead of a generic "读不到".
    private string? _proxyError;
    private bool _busy;
    private bool _probing;
    private bool _dark;
    private string? _accent;

    // The page currently in PageHost, so lite_mode can tell whether a live page
    // is on screen when the mode ends.
    private string _page = "home";

    // Last status-bar state, kept so a language switch can repaint the bottom
    // bar without another core round trip.
    private CoreEndpoint? _endpoint;
    private string? _coreDownMessage;

    // lite_mode: a core setting that switches off shell-side timers. _followDeferred
    // / _autoDeferred say "start this again the next time that page is opened";
    // _autoBeforeLite remembers the traffic switch so ending lite mode restores it.
    private bool _liteMode;
    private bool _autoBeforeLite;
    private bool _followDeferred;
    private bool _autoDeferred;

    // The settings document as the core last returned it. Kept whole so a save
    // can carry the fields this page does not edit; null means "not read yet".
    private JsonObject? _settingsDocument;
    private bool? _autostart;
    private AppInfo? _appInfo;
    private bool? _elevated;

    // ---- shell lifetime (tray icon, single instance, close handling) -------
    private TrayService? _tray;

    // Set only by the two sanctioned exit paths (tray Loc.T("tray.quit"), close_to_tray=false).
    // Anything else reaching OnClosing is a hide-to-tray request instead.
    private bool _allowClose;
    private bool _exiting;

    // Tray-only liveness: keeps the two engine entries honest while the window is
    // hidden, and lets a restarted core be picked up without showing the window.
    private DispatcherTimer? _trayHeartbeat;
    private bool _trayHeartbeatBusy;

    /// <summary>
    /// P4-S8: the shell's own global hotkeys. One instance per window; it owns the
    /// message hook and the four <c>RegisterHotKey</c> registrations.
    /// </summary>
    private HotkeyService? _hotkeys;

    /// <summary>The four raw chord strings last registered, so a refresh that did
    /// not change the document does not unregister and re-register every tick.</summary>
    private string? _hotkeySignature;
    private DateTime _lastCoreRecoveryUtc;

    public MainWindow()
    {
        InitializeComponent();
        BuildPages();
        // The theme is the shell's own preference, stored beside the core
        // endpoint but in its own file; the core never reads it.
        var shellUi = ShellUi.Read();
        ApplyTheme(shellUi.Dark, persist: false);
        if (ShellUi.LastError is { } themeError)
        {
            Log($"读主题失败，回退浅色：{themeError}");
        }
        // The accent is stored in the same shell file but applied separately: it
        // rewrites the four accent tokens in both theme dictionaries, so it has
        // to run after the theme exists and before the first paint.
        _accent = shellUi.Accent;
        ApplyAccent(_accent, persist: false);
        _settingsView.LoadAccent(_accent);

        // Nav labels and the page header are painted from the catalogs (see
        // Loc). A language switch re-runs exactly those two, not a full page
        // render: the pages keep their scroll/selection state.
        LocalizeShell();
        Loc.Changed += OnLanguageChanged;
        ShowPage("home");

        Opened += async (_, _) =>
        {
            // The theme dictionaries are merged lazily, so a token rewrite in the
            // constructor can be too early on some launches. Re-run it once the
            // window is open: it is idempotent and fixes the "colour stayed
            // indigo after a restart" case without a second code path.
            ApplyAccent(_accent, persist: false);

            // A throw in a size fix must not swallow the first refresh: on the
            // 1280×800 test box it did exactly that, leaving an empty node list
            // that only the 刷新 button could fill.
            try
            {
                FitsScreen();
            }
            catch (Exception error)
            {
                Note(error);
            }
            await RefreshAsync();
        };

        // WindowState has to be set after the window exists, and it is the
        // backstop for screens where even the shrink below cannot fit the
        // design size (Avalonia does not clamp the window for us).
        Opened += (_, _) =>
        {
            try
            {
                if (!FitsScreen())
                {
                    WindowState = WindowState.Maximized;
                }
            }
            catch (Exception error)
            {
                Note(error);
            }

            // The platform applies Width/Height asynchronously and lays the
            // content out once at the old size. Measured: the right-aligned
            // toolbar stayed outside the visible area after the shrink until a
            // second layout pass ran. Settle again after the dust does.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    SettlePlacement();
                    UpdateLayout();
                }
                catch (Exception error)
                {
                    Note(error);
                }
            };
            timer.Start();
        };
    }

    private void BuildPages()
    {
        _homeView = new HomeView();
        _homeView.StartRequested += async (_, _) => await StartSelectedAsync();
        _homeView.StopRequested += async (_, _) => await StopEngineAsync();
        _homeView.LatencyProbeRequested += async (_, _) => await ProbeProxyLatencyAsync();
        _homeView.SpeedProbeRequested += async (_, _) => await ProbeProxySpeedAsync();

        _nodesView = new NodesView();
        _nodesView.RefreshRequested += async (_, _) => await RefreshAsync();
        _nodesView.TestAllRequested += async (_, _) => await ProbeAllAsync();
        _nodesView.StartRequested += async (_, node) => await StartNodeAsync(node);
        _nodesView.LatencyRequested += async (_, node) => await ProbeNodeAsync(node);
        _nodesView.RealDelayRequested += async (_, node) => await ProbeNodeRealAsync(node);
        _nodesView.OfflineDelayRequested += async (_, node) => await ProbeNodeOfflineAsync(node);
        _nodesView.ClearProbesRequested += async (_, _) => await ClearNodeProbesAsync();
        _nodesView.MoveRequested += async (_, request) => await MoveNodeAsync(request);
        _nodesView.EditRequested += async (_, nodeId) => await OpenNodeEditorAsync(nodeId);
        _nodesView.DeleteRequested += async (_, ids) => await DeleteNodesAsync(ids);
        _nodesView.TagRequested += async (_, request) => await TagNodesAsync(request);
        _nodesView.SaveRequested += async (_, request) => await SaveNodeAsync(request);
        _nodesView.ImportPreviewRequested += async (_, request) => await PreviewImportAsync(request);
        _nodesView.ImportRequested += async (_, request) => await ImportNodesAsync(request);
        _nodesView.ExportLinksRequested += async (_, ids) => await ExportLinksAsync(ids);
        _nodesView.LinkRequested += async (_, node) => await ExportNodeLinkAsync(node);
        _nodesView.QrRequested += async (_, node) => await ExportNodeQrAsync(node);

        _subscriptionsView = new SubscriptionsView();
        _subscriptionsView.RefreshRequested += async (_, _) => await RefreshAsync();
        _subscriptionsView.RefreshDueRequested += async (_, _) => await RefreshDueSubscriptionsAsync();
        _subscriptionsView.SaveRequested += async (_, args) => await SaveSubscriptionAsync(args.Draft, args.IsNew);
        _subscriptionsView.UpdateRequested += async (_, item) => await RefreshSubscriptionAsync(item.Id);
        _subscriptionsView.ToggleRequested += async (_, item) => await ToggleSubscriptionAsync(item);
        _subscriptionsView.DeleteRequested += async (_, item) => await DeleteSubscriptionAsync(item);

        _profilesView = new ProfilesView();
        _profilesView.RefreshRequested += async (_, _) => await RefreshAsync();
        _profilesView.CreateRequested += async (_, name) => await CreateProfileAsync(name);
        _profilesView.RenameRequested += async (_, args) => await RenameProfileAsync(args.Item, args.Name);
        _profilesView.DeleteRequested += async (_, item) => await DeleteProfileAsync(item);
        _profilesView.SwitchRequested += async (_, item) => await SwitchProfileAsync(item);
        _profilesView.MergeRequested += async (_, args) => await SetProfileMergeAsync(args.Item, args.Text);

        _routingView = new RoutingView();
        _routingView.RefreshRequested += async (_, _) => await RefreshAsync();
        _routingView.SaveRequested += async (_, rule) => await SaveRuleAsync(rule);
        _routingView.TestRequested += async (_, domain) => await TestDomainAsync(domain);
        _routingView.MoveRequested += async (_, args) => await MoveRuleAsync(args.Id, args.Delta);
        _routingView.ToggleRequested += async (_, id) => await ToggleRuleAsync(id);
        _routingView.DeleteRequested += async (_, rule) => await DeleteRuleAsync(rule);
        _routingView.ProcessListRequested += async (_, _) => await PickProcessAsync();

        _ruleSetsView = new RuleSetsView();
        _ruleSetsView.RefreshRequested += async (_, _) => await RefreshAsync();
        _ruleSetsView.CreateRequested += async (_, args) => await CreateRuleSetAsync(args.Name, args.Url);
        _ruleSetsView.ToggleRequested += async (_, id) => await ToggleRuleSetAsync(id);
        _ruleSetsView.RefreshSetRequested += async (_, id) => await RefreshRuleSetAsync(id);
        _ruleSetsView.SetTextRequested += async (_, args) => await SetRuleSetTextAsync(args.Id, args.Text);
        _ruleSetsView.RenameRequested += async (_, args) => await RenameRuleSetAsync(args.Set, args.Name, args.Url);
        _ruleSetsView.DeleteRequested += async (_, set) => await DeleteRuleSetAsync(set);
        _ruleSetsView.UpdateGeoRequested += async (_, _) => await UpdateGeoAssetsAsync();

        _groupsView = new GroupsView();
        _groupsView.RefreshRequested += async (_, _) => await RefreshAsync();
        _groupsView.CreateRequested += async (_, draft) => await CreateGroupAsync(draft);
        _groupsView.UpdateRequested += async (_, draft) => await UpdateGroupAsync(draft);
        _groupsView.ToggleRequested += async (_, id) => await ToggleGroupAsync(id);
        _groupsView.SelectMemberRequested += async (_, args) => await SelectGroupMemberAsync(args.GroupId, args.NodeId);
        _groupsView.DelayRequested += async (_, id) => await ProbeGroupDelayAsync(id);
        _groupsView.DeleteRequested += async (_, id) => await DeleteGroupAsync(id);

        _trafficView = new TrafficPage();
        _trafficView.RefreshRequested += async (_, _) => await RefreshTrafficAsync();
        _trafficView.CloseRequested += async (_, id) => await CloseConnectionAsync(id);
        _trafficView.CloseAllRequested += async (_, _) => await CloseAllConnectionsAsync();
        _trafficView.ClearHistoryRequested += async (_, _) => await ClearTrafficHistoryAsync();

        _logsView = new LogsView();
        _logsView.TailRequested += async (_, args) => await LoadLogTailAsync(args.Kind, args.Lines);
        _logsView.DeltaRequested += async (_, args) => await LoadLogDeltaAsync(args.Kind, args.Since);
        _logsView.ClearRequested += async (_, kind) => await ClearLogAsync(kind);

        _settingsView = new SettingsView();
        _settingsView.SaveRequested += async (_, document) => await SaveSettingsAsync(document);
        _settingsView.ReloadRequested += async (_, _) => await ReloadSettingsAsync();
        _settingsView.ElevationRestartRequested += (_, _) => _ = RestartElevatedAsync();
        // P4-S1: the two answers that need a core round trip stay in the window,
        // which owns the client and the busy state.
        _settingsView.StaleApplyRequested += async (_, _) => await ApplySavedSettingsAsync();
        _settingsView.RestoreProxyRequested += async (_, _) => await RestoreSystemProxyAsync();
        // The accent is the shell's own preference (shell-ui.json), so this path
        // never goes through the core and never waits for a save round trip.
        _settingsView.AccentChanged += (_, accent) => ApplyAccent(accent, persist: true);
        // P4-S5: engine discovery and the config preview are core round trips, so
        // they stay in the window like every other channel.
        _settingsView.EngineRefreshRequested += async (_, _) => await RefreshEngineInfoAsync(force: true);
        _settingsView.EnginePreviewRequested += (_, _) => _ = PreviewEngineConfigAsync();
        // P4-S9: kernel update + kernel service are core round trips (the update
        // downloads a 17–33 MB archive, the service waits for the SCM), so they
        // stay in the window like every other channel and go through the busy gate.
        _settingsView.KernelCheckRequested += async (_, kind) => await KernelCheckAsync(kind);
        _settingsView.KernelInstallRequested += async (_, kind) => await KernelInstallAsync(kind);
        _settingsView.ServiceInstallRequested += async (_, _) => await InstallKernelServiceAsync();
        _settingsView.ServiceUninstallRequested += async (_, _) => await UninstallKernelServiceAsync();

        _aboutView = new AboutView();
        _aboutView.RefreshRequested += async (_, _) => await RefreshAsync();
        _aboutView.CheckUpdateRequested += async (_, _) => await CheckUpdateAsync();
        _aboutView.ExitIpRequested += async (_, _) => await ProbeExitIpAsync();
        // P4-S12: the diagnostics package needs the core for every entry, so the
        // button starts disabled and RenderConnected turns it on.
        _aboutView.DiagnosticsRequested += async (_, _) => await ExportDiagnosticsAsync();
        _aboutView.SetCoreConnected(false);

        _pages["home"] = _homeView;
        _pages["nodes"] = _nodesView;
        _pages["subscriptions"] = _subscriptionsView;
        _pages["profiles"] = _profilesView;
        _pages["routing"] = _routingView;
        _pages["ruleSets"] = _ruleSetsView;
        _pages["groups"] = _groupsView;
        _pages["connections"] = _trafficView;
        _pages["logs"] = _logsView;
        _pages["settings"] = _settingsView;
        _pages["about"] = _aboutView;

        _navButtons =
        [
            NavHome, NavNodes, NavRouting, NavGroups, NavProfiles, NavRuleSets,
            NavSubscriptions, NavConnections, NavLogs, NavSettings, NavAbout,
        ];
    }

    /// <summary>
    /// The design size assumes a 1080p desktop at 100%. On a smaller or scaled
    /// screen that window would hang off the edge, taking the page buttons with
    /// it — measured at 1280×800 and 200%, where Loc.T("home.control.start") sat outside the
    /// display. Shrink to the working area instead, and lower the minimum the
    /// same way so the clamp can always win.
    /// </summary>
    private bool FitsScreen()
    {
        // Avalonia's Screen.WorkingArea lies on this box: it reports a
        // 1920×1140 desktop while the real display is 1280×800 at 1.5×, so a
        // 1120-wide window "fits" and gets pushed off the left edge — measured,
        // the nav column sat at x = -42. Ask Win32 for the physical work area
        // instead, shrink against that, and place the window inside it here;
        // this is the only place that knows both units.
        var host = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        var scale = host is null || host.Scaling <= 0 ? 1 : host.Scaling;

        var work = WorkArea();
        if (work.Width <= 0 || work.Height <= 0)
        {
            return true;
        }

        var maxWidth = work.Width / scale;
        var maxHeight = work.Height / scale;
        MinWidth = Math.Min(MinWidth, maxWidth);
        MinHeight = Math.Min(MinHeight, maxHeight);
        if (Width > maxWidth)
        {
            Width = Math.Max(MinWidth, maxWidth);
        }
        if (Height > maxHeight)
        {
            Height = Math.Max(MinHeight, maxHeight);
        }

        var physicalWidth = (int)Math.Round(Width * scale);
        var physicalHeight = (int)Math.Round(Height * scale);
        Position = new PixelPoint(
            work.X + Math.Max(0, (work.Width - physicalWidth) / 2),
            work.Y + Math.Max(0, (work.Height - physicalHeight) / 2));
        SettlePlacement();
        return Width <= maxWidth && Height <= maxHeight;
    }

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);

    /// <summary>
    /// Measured, not assumed. On the test box Avalonia's Scaling said 1.5 while
    /// the window rendered 1 pixel per DIP, so Width x scale overshot the display
    /// by 15 px: the right edge was cut at 844 and the nav sat at x = 0. Ask for
    /// the real window rect and the real screen, then shrink and nudge until it
    /// genuinely fits.
    /// </summary>
    private double hostScale()
    {
        var host = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        return host is null || host.Scaling <= 0 ? 1 : host.Scaling;
    }

    /// <summary>Pixels per DIP as actually composited, measured from the live
    /// window rect. <see cref="hostScale"/> is what Avalonia reports and it can
    /// disagree with the compositor (I-06/I-07); prefer the measurement and use
    /// the report only before the first layout pass.</summary>
    private double MeasureDipFactor(IntPtr handle)
    {
        if (GetWindowRect(handle, out var rect) && Bounds.Width > 1)
        {
            var measured = (rect.Right - rect.Left) / Bounds.Width;
            if (measured is > 0.5 and < 4)
            {
                return measured;
            }
        }
        return Math.Max(0.5, hostScale());
    }

    private void SettlePlacement()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        var screenWidth = GetSystemMetrics(SmCxScreen);
        var screenHeight = GetSystemMetrics(SmCyScreen);
        if (handle == IntPtr.Zero || screenWidth <= 0 || screenHeight <= 0)
        {
            return;
        }

        // Maximizing was the wrong answer here: this box reports a 1920x1140
        // work area at 1.5x while the real display is 844 px wide, so a maximized
        // window is laid out at 1280 DIP and Windows clips the right third —
        // measured, the delete dialog sat half outside the screen. Shrink in DIP
        // against the real screen instead, then let the layout pass catch up.
        // The cap uses the measured pixels-per-DIP, not the reported Scaling: on
        // the 844x795 box the report was wrong, the window rendered wider than the
        // display, and the page's right edge (notice bar, empty-state text, card
        // corners) was cut. The fit loop below then verifies with GetWindowRect.
        if (screenWidth < 1140 || screenHeight < 760)
        {
            var dipFactor = MeasureDipFactor(handle);
            var dipW = Math.Max(320, Math.Floor((screenWidth - 16) / dipFactor));
            var dipH = Math.Max(240, Math.Floor((screenHeight - 16) / dipFactor));
            MinWidth = Math.Min(MinWidth, dipW);
            MinHeight = Math.Min(MinHeight, dipH);
            if (Width > dipW) { Width = dipW; }
            if (Height > dipH) { Height = dipH; }
            UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        for (var pass = 0; pass < 3; pass++)
        {
            if (!GetWindowRect(handle, out var rect))
            {
                return;
            }

            // Compare the real rect against the real screen: a window can be
            // narrower than the display and still hang off the right edge
            // (measured 841 px wide at x = 9 on an 844 px screen).
            var overRight = rect.Right - screenWidth;
            var overBottom = rect.Bottom - screenHeight;
            var underLeft = -rect.Left;
            var underTop = -rect.Top;
            if (overRight <= 0 && overBottom <= 0 && underLeft <= 0 && underTop <= 0)
            {
                return;
            }

            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            var dipWidth = Bounds.Width <= 1 ? width : Bounds.Width;
            var dipHeight = Bounds.Height <= 1 ? height : Bounds.Height;
            var factorX = width / dipWidth;
            var factorY = height / dipHeight;

            if (overRight > 0 && factorX > 0)
            {
                var target = Math.Max(320, Math.Floor(dipWidth - (overRight + 10) / factorX));
                MinWidth = Math.Min(MinWidth, target);
                Width = target;
            }

            if (overBottom > 0 && factorY > 0)
            {
                var target = Math.Max(240, Math.Floor(dipHeight - (overBottom + 10) / factorY));
                MinHeight = Math.Min(MinHeight, target);
                Height = target;
            }

            Position = new PixelPoint(
                Math.Max(0, Position.X - Math.Max(0, underLeft)),
                Math.Max(0, Position.Y - Math.Max(0, underTop)));
            UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private const uint SpiGetWorkArea = 0x0030;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, out NativeRect data, uint winIni);

    /// <summary>
    /// The physical work area, excluding the taskbar. Falls back to whatever
    /// Avalonia thinks when the call is unavailable.
    /// </summary>
    private PixelRect WorkArea()
    {
        if (OperatingSystem.IsWindows()
            && SystemParametersInfo(SpiGetWorkArea, 0, out var native, 0)
            && native.Right > native.Left
            && native.Bottom > native.Top)
        {
            return new PixelRect(
                native.Left,
                native.Top,
                native.Right - native.Left,
                native.Bottom - native.Top);
        }

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        return screen?.WorkingArea ?? default;
    }

    /// <summary>
    /// A one-line breadcrumb next to the binary: this window has no console, and
    /// a swallowed exception there reads as "the app did nothing". Only failures
    /// and the last operation's error are written.
    /// </summary>
    internal static void Log(string message)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(AppContext.BaseDirectory, "shell.log"),
                DateTime.Now.ToString("HH:mm:ss") + " " + message + Environment.NewLine);
        }
        catch
        {
            // Logging must never be the reason a window fails to open.
        }
    }

    private static void Note(Exception error) => Log($"{error.GetType().Name}: {error.Message}");

    // ---- shell lifetime: tray icon, hidden start, close, second instance ---

    /// <summary>
    /// Create the notification-area icon and route its four entries at the shell's
    /// existing actions. Called by <see cref="App"/> once, before the window is
    /// shown, so a start_minimized launch already owns a tray and a way back.
    /// </summary>
    internal void InitializeShell()
    {
        var tray = new TrayService();
        tray.ShowRequested += RestoreFromTray;
        tray.StartRequested += () => _ = StartSelectedAsync();
        tray.StopRequested += () => _ = StopEngineAsync();
        tray.ExitRequested += () => _ = ExitApplicationAsync();
        // P4-S12: a node row is a core round trip (save settings, reload a running
        // kernel); 「还有 N 个…」 opens the page that can show all of them.
        tray.NodeRequested += (id, name) => _ = SelectNodeFromTrayAsync(id, name);
        tray.NodesPageRequested += ShowNodesPageFromTray;
        // Re-read /status and the node list each time the menu opens: a menu built
        // from the last render can offer Loc.T("home.control.stop") for an engine that already
        // stopped, or check a node the core no longer uses.
        tray.MenuOpening += () => _ = RefreshTrayMenuAsync();
        _tray = tray;

        tray.UpdateStatus(_status?.Running);
        StartTrayHeartbeat();
        // P4-S8: attach the hotkey hook now, before the window is shown. Showing
        // is what creates the HWND in the common path, but TryGetPlatformHandle
        // materialises it here too, so a start_minimized launch (which never
        // calls Show) still owns registered chords. The settings document is only
        // read later by RefreshAsync; RenderConnected re-runs the registration
        // once it is available.
        AttachHotkeys();
    }

    // ---- P4-S8: global hotkeys -------------------------------------------

    /// <summary>
    /// Wire the shell's own hotkeys: one Win32 message hook on the main window,
    /// then register whatever the settings document currently holds. Called from
    /// <see cref="InitializeShell"/> (both a shown and a hidden launch) and again
    /// from <see cref="RenderConnected"/> after the document is read.
    /// </summary>
    private void AttachHotkeys()
    {
        if (_hotkeys is not null)
        {
            return;
        }

        try
        {
            IntPtr handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
            {
                Log("热键：拿不到主窗口句柄，无法注册全局热键。");
                _settingsView.ShowHotkeyUnavailable(Loc.T("hotkey.unregisteredNoHandle"));
                return;
            }

            _hotkeys = new HotkeyService(this, handle, DispatchHotkey);
            Log($"热键：消息钩子已挂到主窗口 hwnd=0x{handle.ToInt64():X}。");
            RegisterHotkeysFromDocument(force: true);
        }
        catch (Exception error)
        {
            Note(error);
            _settingsView.ShowHotkeyUnavailable(Loc.F("hotkey.unregisteredInit", error.Message));
        }
    }

    /// <summary>
    /// WndProc runs on the UI thread already; the dispatch is posted so a chord
    /// handler that awaits core calls never runs inside the message pump.
    /// </summary>
    private void DispatchHotkey(HotkeyAction action)
    {
        Log($"热键：触发 {action.DisplayName()}（id={(int)action}）。");
        Dispatcher.UIThread.Post(() => _ = RunHotkeyAsync(action));
    }

    private async Task RunHotkeyAsync(HotkeyAction action)
    {
        try
        {
            switch (action)
            {
                case HotkeyAction.Toggle:
                    await ToggleEngineHotkeyAsync();
                    break;
                case HotkeyAction.Window:
                    ToggleWindowHotkey();
                    break;
                case HotkeyAction.Mode:
                    await CycleModeHotkeyAsync();
                    break;
                case HotkeyAction.TestAll:
                    await ProbeAllAsync();
                    break;
            }
        }
        catch (Exception error)
        {
            Note(error);
            Log($"热键：{action.DisplayName()} 执行失败：{error.GetType().Name}: {error.Message}");
            StatusText.Text = Loc.F("hotkey.actionFailed", error.Message);
        }
    }

    /// <summary>
    /// Toggle: running → stop; stopped → start the same node priority the settings
    /// page uses (a running kernel cannot exist here, so: node page selection,
    /// then <c>last_node_id</c>), with the node page's engine kind.
    /// </summary>
    private async Task ToggleEngineHotkeyAsync()
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("common.coreDownFirstRefresh");
            return;
        }

        // The cached status lags whenever the kernel was started or stopped by
        // something other than this window (tray menu, another page's button, a
        // core restart). A hotkey that decides from a stale copy either starts a
        // second kernel or silently "only saves", so ask the core first.
        await RefreshStatusOnlyAsync();
        bool running = _status?.Running == true;
        Log($"热键：启停内核（当前 running={running}）。");
        if (running)
        {
            await StopEngineAsync();
            return;
        }

        string? nodeId = _nodesView.SelectedNode?.Id;
        if (string.IsNullOrEmpty(nodeId) && _settingsDocument is { } document)
        {
            string stored = SettingsDocument.Str(document, "last_node_id", string.Empty);
            nodeId = stored.Length > 0 ? stored : null;
        }
        // Last resort: the same first-node fallback the home page's 启动 button
        // uses, so a fresh profile with no explicit selection can still start.
        nodeId ??= _nodes.FirstOrDefault()?.Id;
        if (string.IsNullOrEmpty(nodeId))
        {
            StatusText.Text = Loc.T("hotkey.noNode");
            return;
        }

        string kind = _nodesView.EngineKind;
        string id = nodeId!;
        await RunBusyAsync(
            Loc.F("hotkey.startingKernel", (kind == "sing-box" ? "sing-box" : "Xray")),
            () => client.StartAsync(id, kind));
    }

    /// <summary>Window: hide when it is up; restore (show + activate + un-minimise) when not.</summary>
    private void ToggleWindowHotkey()
    {
        bool up = IsVisible && WindowState != WindowState.Minimized;
        Log($"热键：显示/隐藏窗口（IsVisible={IsVisible}, state={WindowState}）。");
        if (up)
        {
            Hide();
            return;
        }
        RestoreFromTray();
    }

    /// <summary>
    /// Mode: walk rule → global → direct → rule. Save first (whole document, new
    /// mode) so the change is persisted even with the kernel off; then ask the
    /// core to restart the running kernel so it picks the new mode up.
    /// </summary>
    private async Task CycleModeHotkeyAsync()
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("common.coreDownFirstRefresh");
            return;
        }
        if (_settingsDocument is not { } current)
        {
            StatusText.Text = Loc.T("hotkey.noSettings");
            return;
        }

        // Same reason as the toggle hotkey: decide from the core's live status, not
        // from the copy this window last painted.
        await RefreshStatusOnlyAsync();
        string mode = _status is { Running: true, Mode: { Length: > 0 } liveMode } ? liveMode : _mode ?? "rule";
        string next = mode switch
        {
            "rule" => "global",
            "global" => "direct",
            "direct" => "rule",
            _ => "rule",
        };
        Log($"热键：切换代理模式 {mode} → {next}。");

        try
        {
            JsonObject payload = (JsonObject)current.DeepClone();
            payload["mode"] = next;
            JsonObject saved = await client.SaveSettingsAsync(payload, null);
            _settingsDocument = saved;
            _mode = SettingsDocument.Str(saved, "mode", next);
            _settingsView.LoadDocument(saved);
            _settingsView.SetModeRun(_status?.Running == true ? _status.Mode : null, _status?.Running ?? false);

            string message;
            if (_status is { Running: true, NodeId: { Length: > 0 } nodeId })
            {
                string kind = _status.Kind is { Length: > 0 } runningKind ? runningKind : _nodesView.EngineKind;
                CoreStatus applied = await client.EngineApplyAsync(nodeId, kind);
                _status = applied;
                message = Loc.F("hotkey.modeSwitchedRunning", CoreStatus.ModeLabel(next), applied.KindLabel, applied.Pid);
            }
            else
            {
                message = Loc.F("hotkey.modeSwitchedSaved", CoreStatus.ModeLabel(next));
            }

            await RefreshAsync();
            StatusText.Text = message;
            // The acceptance driver reads shell.log; a silent success would look
            // like a hang from the outside (S8, §93).
            Log($"热键：{message}（core 现在 mode={_status?.Mode ?? "?"}, pid={_status?.Pid ?? 0}）");
        }
        catch (Exception error)
        {
            Note(error);
            Log($"热键：切换代理模式失败：{error.GetType().Name}: {error.Message}");
            StatusText.Text = Loc.F("hotkey.modeFailed", error.Message);
        }
    }

    /// <summary>
    /// Register the four chords from the current document. Re-registering is a
    /// full unregister-then-register (the task requires it); the signature guard
    /// keeps a per-tick refresh from churning the OS registrations.
    /// </summary>
    private void RegisterHotkeysFromDocument(bool force)
    {
        if (_hotkeys is null || _settingsDocument is not { } document)
        {
            return;
        }
        RegisterHotkeysFrom(document, force);
    }

    /// <summary>
    /// The real work: read the four chord strings out of <paramref name="document"/>
    /// and hand them to the service. Also used on a rejected save, so the hints and
    /// shell.log describe what the user just typed even when the core refuses the
    /// whole document before it is stored.
    /// </summary>
    private void RegisterHotkeysFrom(JsonObject document, bool force)
    {
        if (_hotkeys is null)
        {
            return;
        }

        var bindings = new Dictionary<HotkeyAction, string>
        {
            [HotkeyAction.Toggle] = SettingsDocument.Str(document, "hotkey_toggle", SettingsDocument.DefaultHotkeyToggle),
            [HotkeyAction.Window] = SettingsDocument.Str(document, "hotkey_window", SettingsDocument.DefaultHotkeyWindow),
            [HotkeyAction.Mode] = SettingsDocument.Str(document, "hotkey_mode", SettingsDocument.DefaultHotkeyMode),
            [HotkeyAction.TestAll] = SettingsDocument.Str(document, "hotkey_test_all", SettingsDocument.DefaultHotkeyTestAll),
        };
        string signature = string.Join("\n", HotkeyActions.All.Select(action => bindings[action].Trim()));
        if (!force && signature == _hotkeySignature)
        {
            return;
        }

        IReadOnlyList<HotkeyRegistration> results = _hotkeys.RegisterAll(bindings);
        _hotkeySignature = signature;
        _settingsView.ShowHotkeyRegistration(results);
    }

    /// <summary>
    /// While the window is hidden, the tray menu is the only surface: poll
    /// <c>GET /status</c> every five seconds so the two engine entries never
    /// describe a state that changed behind the shell's back (the core's own
    /// hotkey can start or stop the engine without telling the shell). When the
    /// core is unreachable, retry a full refresh every thirty seconds so a core
    /// restarted while the shell sits in the tray is picked up again.
    /// </summary>
    private void StartTrayHeartbeat()
    {
        // lite_mode: no periodic work while hidden. /status is still read when the
        // tray menu opens and on every explicit refresh, so the menu stays honest.
        if (_liteMode)
        {
            Log("精简模式：不建立托盘心跳。");
            return;
        }
        if (_trayHeartbeat is not null)
        {
            return;
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => _ = TrayHeartbeatAsync();
        timer.Start();
        _trayHeartbeat = timer;
    }

    private void StopTrayHeartbeat()
    {
        _trayHeartbeat?.Stop();
        _trayHeartbeat = null;
    }

    private async Task TrayHeartbeatAsync()
    {
        if (_trayHeartbeatBusy || (IsVisible && WindowState != WindowState.Minimized))
        {
            return;
        }

        _trayHeartbeatBusy = true;
        try
        {
            if (_client is not null)
            {
                await RefreshTrayStatusAsync();
                return;
            }

            if (DateTime.UtcNow - _lastCoreRecoveryUtc < TimeSpan.FromSeconds(30))
            {
                return;
            }

            _lastCoreRecoveryUtc = DateTime.UtcNow;
            await RefreshAsync();
        }
        catch (Exception error)
        {
            Note(error);
        }
        finally
        {
            _trayHeartbeatBusy = false;
        }
    }

    /// <summary>
    /// First data read for a launch that went straight to the tray: the window is
    /// built but never shown, so its <c>Opened</c> handler never runs. Without this
    /// the tray would have neither node list nor engine status to act on.
    /// </summary>
    internal async Task RefreshWhileHiddenAsync()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception error)
        {
            // Startup must not die because a hidden refresh failed.
            Note(error);
        }
    }

    /// <summary>
    /// Bring the existing window back: the tray icon, the tray's Loc.T("tray.showMain"), and a
    /// second process copy all end up here.
    /// </summary>
    internal void RestoreFromTray()
    {
        if (!IsVisible)
        {
            Show();
        }

        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        BringToForeground();
    }

    /// <summary>
    /// Restore + foreground at the Win32 level. <c>Activate()</c> alone can be
    /// refused when the foreground lock belongs to another process, which is
    /// exactly the second-instance case.
    /// </summary>
    private void BringToForeground()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            IntPtr handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            ShowWindow(handle, SwRestore);
            SetForegroundWindow(handle);
        }
        catch (Exception error)
        {
            Note(error);
        }
    }

    /// <summary>
    /// close_to_tray decides what the title-bar X and <c>WM_CLOSE</c> do.
    /// Read fresh from the last saved document so a toggle takes effect on the
    /// next click without a restart; while the core is unreachable the document is
    /// null and the core default (<c>true</c>) applies.
    /// </summary>
    private bool CloseToTray =>
        _settingsDocument is { } document
            ? SettingsDocument.Flag(document, "close_to_tray", fallback: true)
            : true;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose && !_exiting)
        {
            if (CloseToTray)
            {
                // Hide instead of exit: the tray keeps the process (and the core)
                // alive, and the window comes back from the tray icon.
                e.Cancel = true;
                Hide();
                Log("关闭：close_to_tray=true，窗口隐藏到托盘。");
                return;
            }

            // close_to_tray=false: this X must really exit, but /shutdown has to
            // run first or the core keeps the system proxy pointed at a dead port.
            // Cancel now, exit asynchronously, then close with _allowClose set.
            e.Cancel = true;
            _ = ExitApplicationAsync();
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>True once the single exit path has started (App's shutdown hook reads it).</summary>
    internal bool IsExiting => _exiting;

    /// <summary>
    /// The one exit path: stop the core this shell started (which is what restores
    /// the system proxy), drop the tray, then end the process. Idempotent — a double
    /// click on Loc.T("tray.quit") runs the core call once. A core that was already running when
    /// the shell started is nobody's to kill here: CoreProcess tracks ownership.
    /// </summary>
    internal async Task ExitApplicationAsync()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;

        try
        {
            await CoreProcess.ShutdownOwnedAsync();
        }
        catch (Exception error)
        {
            // A core that already died is not a reason to keep the shell alive.
            Log($"退出：关停自己起的 core 失败，仍然退出：{error.GetType().Name}: {error.Message}");
        }

        _client?.Dispose();
        _client = null;

        StopTrayHeartbeat();
        _tray?.Dispose();
        _tray = null;

        // P4-S8: release every RegisterHotKey before the window (and its handle)
        // goes away, and unhook WndProc. Best effort — Dispose logs failures.
        _hotkeys?.Dispose();
        _hotkeys = null;

        _allowClose = true;
        Close();

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    /// <summary>
    /// Loc.T("settings.elevate.restart"): relaunch this exe through the shell with the runas verb,
    /// then exit. The new copy waits for this pid (<c>--relaunch-wait</c>) and only
    /// then takes the single-instance mutex, so the handover never bounces off the
    /// guard. A cancelled UAC prompt (error 1223) or any other failure is shown in
    /// the settings card and the shell keeps running — declining elevation is not
    /// a reason to lose the window.
    /// </summary>
    private async Task RestartElevatedAsync()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            _settingsView.ShowElevationFailure(Loc.T("elevate.noExe"));
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = $"--relaunch-wait={Environment.ProcessId}",
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = true,
            Verb = "runas",
        };

        try
        {
            Process.Start(startInfo);
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            // ERROR_CANCELLED: the user said no at the UAC prompt.
            Log("提权：用户在 UAC 里取消了授权，继续以普通权限运行。");
            _settingsView.ShowElevationFailure(Loc.T("elevate.cancelled"));
            return;
        }
        catch (Exception error)
        {
            Log($"提权：重启失败：{error.GetType().Name}: {error.Message}");
            _settingsView.ShowElevationFailure(Loc.F("elevate.failed", error.GetType().Name, error.Message));
            return;
        }

        Log("提权：已拉起管理员实例，关闭当前窗口。");
        await ExitApplicationAsync();
    }

    /// <summary>
    /// What the tray's radio mark follows. While a kernel runs it is the core's
    /// <c>/status.node_id</c> (a hotkey, the window or another instance can move
    /// it behind our back). With no kernel it is the saved <c>last_node_id</c> —
    /// the node a 「启动」 click would start, and the value a tray pick just wrote
    /// — because core can only report a node id for a kernel it started.
    /// </summary>
    private string? TrayCurrentNodeId()
    {
        if (_status is { Running: true, NodeId: { Length: > 0 } running })
        {
            return running;
        }
        if (_settingsDocument is null)
        {
            return null;
        }
        string saved = SettingsDocument.Str(_settingsDocument, "last_node_id", string.Empty);
        return saved.Length == 0 ? null : saved;
    }

    /// <summary>
    /// Refresh the tray's engine entries from <c>GET /status</c>. Runs when the menu
    /// opens, so the enable/disable state is the core's answer at that moment.
    /// </summary>
    private async Task RefreshTrayStatusAsync()
    {
        var client = _client;
        if (client is null)
        {
            _tray?.UpdateStatus(null);
            return;
        }

        try
        {
            _status = await client.GetStatusAsync();
            _tray?.UpdateStatus(_status.Running);
            // P4-S12: keep the radio check on the core's answer, not on the last
            // click — the window, a hotkey or another instance can move it.
            _tray?.UpdateCurrentNode(TrayCurrentNodeId());
        }
        catch (Exception error)
        {
            Note(error);
            _tray?.UpdateStatus(null);
        }
    }

    /// <summary>
    /// P4-S12: one menu open = status plus the core's node list. The two are read
    /// in sequence so a failed status read does not leave a stale node check
    /// behind: the node refresh runs regardless and reports its own failure.
    /// </summary>
    private async Task RefreshTrayMenuAsync()
    {
        await RefreshTrayStatusAsync();
        await RefreshTrayNodesAsync();
    }

    /// <summary>
    /// Rebuild the tray's 「节点」 group from <c>POST /node/list_nodes</c>. The core
    /// is the only source: no shell-side copy is trusted, so a node added,
    /// renamed or deleted in the window shows up the next time the menu opens.
    /// A failure is shown as the core's sentence in the one row the group has.
    /// </summary>
    private async Task RefreshTrayNodesAsync()
    {
        var client = _client;
        if (client is null)
        {
            _tray?.UpdateNodes(
                TrayNodeMenuBuilder.Build([], null),
                TrayNodeMenuBuilder.NodeErrorLabel(Loc.T("traffic.coreDownShort")));
            return;
        }

        try
        {
            List<NodeDocument> documents = await client.ListNodesAsync();
            var entries = documents
                .Select(document => new TrayNodeEntry(document.Id, document.Name))
                .ToList();
            _tray?.UpdateNodes(TrayNodeMenuBuilder.Build(entries, TrayCurrentNodeId()), null);
        }
        catch (Exception error)
        {
            Note(error);
            _tray?.UpdateNodes(
                TrayNodeMenuBuilder.Build([], null),
                TrayNodeMenuBuilder.NodeErrorLabel(error.Message));
        }
    }

    /// <summary>
    /// P4-S12: a tray node click has the same semantics as the nodes page's
    /// 「启动」 — the whole settings document is saved with only
    /// <c>last_node_id</c> changed, and a running kernel is asked to reload on the
    /// new node. The tray check moves only after both steps succeeded; a failure
    /// replaces the node rows with the core's sentence (the tray is often the only
    /// surface on screen) and is logged for the case where the window is hidden.
    /// </summary>
    private async Task SelectNodeFromTrayAsync(string nodeId, string name)
    {
        var client = _client;
        if (client is null)
        {
            _tray?.ShowNodeFailure(
                TrayNodeMenuBuilder.SwitchErrorLabel(Loc.T("traffic.coreDownShort")));
            return;
        }
        if (_busy)
        {
            Log($"托盘：正忙，忽略切换节点 {name}（{nodeId}）");
            return;
        }

        _busy = true;
        try
        {
            JsonObject settings = _settingsDocument ?? await client.GetSettingsAsync();
            var payload = (JsonObject)settings.DeepClone();
            payload["last_node_id"] = nodeId;
            JsonObject saved = await client.SaveSettingsAsync(payload, null);
            _settingsDocument = saved;
            _settingsView.LoadDocument(saved);

            CoreStatus? current = _status ?? await client.GetStatusAsync();
            string? reloadedKind = null;
            if (current is { Running: true })
            {
                string kind = string.IsNullOrWhiteSpace(current.Kind)
                    ? _nodesView.EngineKind
                    : current.Kind!;
                _status = await client.EngineApplyAsync(nodeId, kind);
                reloadedKind = kind;
            }

            await RefreshAsync();
            _tray?.UpdateCurrentNode(nodeId);
            if (IsVisible)
            {
                StatusText.Text = reloadedKind is null
                    ? Loc.F("tray.nodeSetNext", name)
                    : Loc.F("tray.nodeSwitched", name, reloadedKind);
            }
            Log(reloadedKind is null
                ? Loc.F("tray.log.nodeSaved", nodeId, name)
                : Loc.F("tray.log.nodeReloaded", nodeId, name, reloadedKind));
        }
        catch (Exception error)
        {
            Note(error);
            string sentence = TrayNodeMenuBuilder.SwitchErrorLabel(error.Message);
            _tray?.ShowNodeFailure(sentence);
            if (IsVisible)
            {
                StatusText.Text = sentence;
            }
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>「还有 N 个…」: the window's nodes page owns the full list.</summary>
    private void ShowNodesPageFromTray()
    {
        RestoreFromTray();
        ShowPage("nodes");
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShowWindow(IntPtr handle, int command);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetForegroundWindow(IntPtr handle);

    // ---- window chrome ----------------------------------------------------

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Control source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        BeginMoveDrag(e);
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnToggleMaximize(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ApplyTheme(bool dark, bool persist = true)
    {
        _dark = dark;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
        ThemeLabel.Text = dark ? Loc.T("sidebar.light") : Loc.T("sidebar.dark");
        if (persist)
        {
            ShellUi.Save(dark, _accent, language: Loc.Current);
            if (ShellUi.LastError is { } error)
            {
                // A theme that silently resets on the next launch would look
                // like a fake switch; say so in the shell log at least.
                Log($"写主题失败：{error}");
            }
        }
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ApplyTheme(!_dark, persist: true);

    /// <summary>
    /// Put the chosen accent on screen and, when asked, into shell-ui.json. Both
    /// theme variants are rewritten, so a later theme flip needs no second call.
    /// A token that cannot be found is a shell.log line, never a silent no-op.
    /// </summary>
    private void ApplyAccent(string? accent, bool persist)
    {
        string? normalized = AccentTheme.Normalize(accent);
        _accent = normalized;
        if (Application.Current is { } app && AccentTheme.Apply(app, normalized) is { } warning)
        {
            Log($"应用强调色失败：{warning}");
        }
        if (persist)
        {
            ShellUi.Save(_dark, normalized, language: Loc.Current);
            if (ShellUi.LastError is { } error)
            {
                Log($"写强调色失败：{error}");
            }
            Log($"强调色已应用：{AccentTheme.Describe(normalized)}");
        }
    }

    /// <summary>
    /// lite_mode is a core setting, but everything it switches off belongs to the
    /// shell: the hidden-window heartbeat, the 1 s log tail, the 1 s traffic poll,
    /// plus one working-set trim. <see cref="App"/> calls this before
    /// <see cref="InitializeShell"/>, so a launch with lite_mode=true never builds
    /// the heartbeat at all (the single refresh from Opened still runs).
    /// </summary>
    internal void ApplyLiteMode(bool lite)
    {
        if (_liteMode == lite)
        {
            return;
        }

        _liteMode = lite;
        if (lite)
        {
            _autoBeforeLite = _trafficView.IsAuto;
            _followDeferred = false;
            _autoDeferred = false;
            _logsView.SuspendFollow();
            _trafficView.SuspendAuto();
            StopTrayHeartbeat();
            Log("精简模式：已停托盘心跳（5 秒）、日志追尾与流量自动刷新（各 1 秒）。");
            TrimWorkingSet(Loc.T("litemode.label"));
            return;
        }

        Log("精简模式关闭：恢复托盘心跳；日志追尾下次打开日志页时自动继续，流量自动刷新按原状态恢复。");
        _logsView.ResumeFollow();
        _trafficView.ResumeAuto();
        StartTrayHeartbeat();
        // Trailing comes back on the next logs visit rather than polling from a
        // page nobody is looking at; the traffic switch restores what it was.
        _followDeferred = true;
        _autoDeferred = _autoBeforeLite;
        _autoBeforeLite = false;
        if (_page == "logs")
        {
            _logsView.StartFollow();
            _followDeferred = false;
        }
        if (_page == "connections" && _autoDeferred)
        {
            _trafficView.StartAuto();
            _autoDeferred = false;
        }
    }

    /// <summary>
    /// Ask Windows to trim this process's working set and write the two MB numbers
    /// to shell.log, so "lite mode shrinks memory" is a measurement, not a claim.
    /// This process only: power.rs also trims WebView2 child processes, which this
    /// shell does not have.
    /// </summary>
    private void TrimWorkingSet(string reason)
    {
        LiteMode.TrimResult result = LiteMode.Trim();
        Log($"精简模式（{reason}）{result.Describe()}");
    }

    // ---- navigation -------------------------------------------------------

    /// <summary>
    /// Paint the parts of the shell chrome that live outside the pages: the 11
    /// sidebar labels and the theme toggle. Called once at startup and again
    /// after a language switch (through <see cref="OnLanguageChanged"/>).
    /// </summary>
    private void LocalizeShell()
    {
        foreach (Button button in _navButtons)
        {
            if (button.Tag is not string page)
            {
                continue;
            }
            foreach (TextBlock label in button.GetLogicalDescendants().OfType<TextBlock>())
            {
                if (label.Classes.Contains("navlabel"))
                {
                    label.Text = Loc.T($"nav.{page}");
                }
            }
        }
        ThemeLabel.Text = _dark ? Loc.T("sidebar.light") : Loc.T("sidebar.dark");
    }

    /// <summary>Repaint the language-dependent chrome after Loc.SetLanguage.</summary>
    private void OnLanguageChanged()
    {
        LocalizeShell();
        ApplyPageHeader(_page);
        ApplyStatusText();
        _tray?.Relocalize();
        RepaintPages();
    }

    /// <summary>
    /// Re-render every page from the snapshot the window already holds, so a
    /// language switch re-words rows, notices and empty states without a core
    /// round trip. A connected core takes the same path a normal refresh takes
    /// (<see cref="RenderConnected"/>); a dead core repaints the "disconnected"
    /// wording without clearing the caches first.
    /// </summary>
    private void RepaintPages()
    {
        if (_status is { } status && _endpoint is { } endpoint)
        {
            RenderConnected(endpoint, status);
            return;
        }

        _homeView.Render(null, _nodes, null, null);
        _nodesView.Render(null, _nodes);
        _subscriptionsView.Render(false, _subscriptions);
        _profilesView.Render(false, _profiles);
        _routingView.Render(false, _rules);
        _ruleSetsView.Render(false, _ruleSets, _geoAssets);
        _groupsView.Render(false, _groupRows, _nodes);
        _trafficView.Render(false, null, _trafficHistory);
        _logsView.Render(false, null);
        _settingsView.RenderDisconnected();
        _settingsView.SetProxyStatus(null, canRestore: false);
        _settingsView.SetModeRun(null, kernelRunning: false);
        _settingsView.SetElevation(_elevated);
        _aboutView.SetCoreConnected(false);
        _aboutView.RenderElevated(_elevated);
    }

    /// <summary>
    /// The page title/subtitle. The subtitle comes from the catalog, which is a
    /// little more specific than the old inline strings (e.g. the Settings
    /// subtitle is the catalog's Loc.T("page.settings.subtitle")).
    /// </summary>
    private void ApplyPageHeader(string page)
    {
        string baseKey = $"page.{page}";
        string title = Loc.T($"{baseKey}.title");
        string subtitle = Loc.T($"{baseKey}.subtitle");
        PageTitle.Text = title == $"{baseKey}.title" ? page : title;
        PageSubtitle.Text = subtitle == $"{baseKey}.subtitle" ? string.Empty : subtitle;
    }

    private void OnNavClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page })
        {
            ShowPage(page);
        }
    }

    private void ShowPage(string page)
    {
        if (_pages.TryGetValue(page, out var view))
        {
            PageHost.Content = view;
        }

        ApplyPageHeader(page);

        foreach (var button in _navButtons)
        {
            button.Classes.Set("active", button.Tag as string == page);
        }

        // Live pages only poll while they are the visible page; a background
        // timer would keep hitting the core from a page nobody is looking at.
        // lite_mode leaves the switches disabled, so these still do not leave a
        // timer running behind the page.
        _page = page;
        if (page == "routing")
        {
            // The group list decides whether the group action is offered and
            // whether a rule's group id still exists, so read it when the page
            // comes into view. A failure is that page's sentence, not a dead
            // core — every other page keeps its snapshot.
            _ = RefreshRoutingGroupsAsync();
        }
        if (page == "connections")
        {
            _ = RefreshTrafficAsync();
        }
        else
        {
            _trafficView.StopAuto();
        }
        if (page != "logs")
        {
            _logsView.StopFollow();
        }
        // A page that was live before lite_mode resumes the first time it comes
        // back on screen, not while it is invisible — and never while lite mode is
        // on, or the deferral would undo the mode it is supposed to honour.
        if (!_liteMode && page == "logs" && _followDeferred)
        {
            _logsView.StartFollow();
            _followDeferred = false;
        }
        if (!_liteMode && page == "connections" && _autoDeferred)
        {
            _trafficView.StartAuto();
            _autoDeferred = false;
        }
    }

    // ---- core calls -------------------------------------------------------

    /// <summary>
    /// Refresh the stored status without repainting anything. Hotkeys fire from
    /// the window's message queue and must not decide from the copy this window
    /// last painted: whatever started or stopped the kernel (tray menu, a page
    /// button, a restart) can be newer than that copy. A failure keeps the old
    /// value instead of clearing it, because "unknown" is not "stopped".
    /// </summary>
    private async Task RefreshStatusOnlyAsync()
    {
        if (_client is not { } client) { return; }
        try { _status = await client.GetStatusAsync(); }
        catch (Exception error) { Note(error); }
    }

    private async Task RefreshAsync()
    {
        _client?.Dispose();
        _client = null;

        // The shell owns the core's lifetime (I-10): an endpoint that is missing,
        // stale, or pointing at a dead pid is repaired here instead of being
        // reported as "go run an exe by hand". EnsureRunning reuses a live core and
        // only launches when there is none, so a refresh also recovers a core that
        // died while the window sat in the tray.
        CoreStartResult ensured = await CoreProcess.EnsureRunningAsync();
        if (ensured.Endpoint is not { } endpoint)
        {
            ShowCoreDown(ensured.Message ?? Loc.T("core.notStarting"));
            return;
        }

        _client = new CoreClient(endpoint);
        try
        {
            var nodes = await _client.GetNodesAsync();
            MergeNodes(nodes);
            // GET /nodes carries five fields only. Tags and the transport/security
            // words live on POST /node/list_nodes; without this the cards would
            // drop their tag line and every layer label on each refresh. A failure
            // here must not blank the page — it just leaves those labels as "—".
            await EnrichNodeLayersAsync(nodes);

            var status = await _client.GetStatusAsync();
            _status = status;

            // The saved system_proxy flag is an intention; this is what Windows
            // really has. A failure here must not blank the page — the card says
            // "读不到" instead of pretending the proxy is off.
            try
            {
                _proxy = await _client.GetSystemProxyStatusAsync();
                _proxyError = null;
            }
            catch (Exception error)
            {
                Note(error);
                _proxy = null;
                _proxyError = error.Message;
            }

            // The saved mode is a separate document; failing to read it must not
            // fail the whole page (the mode card then says "—").
            try
            {
                _mode = await _client.GetSettingsModeAsync();
            }
            catch (Exception error)
            {
                Note(error);
                _mode = status.Mode;
            }

            // Two more lists on the same channel. If either fails, the window
            // treats the core as unreachable — a page showing rows from one
            // successful call and an empty other page would be half true.
            ReplaceAll(_subscriptions, await _client.GetSubscriptionsAsync());
            ReplaceAll(_profiles, await _client.GetProfilesAsync());

            // Slice 3. Rules and rule sets ride the same channel and are part of
            // the same snapshot; the geo files only back the rule-set page's
            // bottom section, so a failure there must not empty the page.
            ReplaceAll(_rules, await _client.GetRulesAsync());
            ReplaceAll(_ruleSets, await _client.GetRuleSetsAsync());
            try
            {
                ReplaceAll(_geoAssets, await _client.GetGeoAssetsAsync());
            }
            catch (Exception error)
            {
                Note(error);
                _geoAssets.Clear();
            }

            // Slice 4. Groups ride the same snapshot. Traffic and logs are live
            // telemetry: a failure there is "no sample right now", never a reason
            // to blank the rest of the window.
            _groups = await _client.GetGroupsAsync();
            RebuildGroupRows();
            // The routing page needs the same list to print a group's name (and
            // to tell a deleted group from an unread list); this snapshot just
            // read it, so hand it over.
            _routingView.SetGroups(true, _groups, null);
            await LoadTrafficSnapshotAsync(_client);

            // Slice 5. The settings document and the three About answers ride
            // the same snapshot, but each is read on its own so one failure
            // shows up as "this card has no answer", not as a dead core.
            try
            {
                _settingsDocument = await _client.GetSettingsAsync();
            }
            catch (Exception error)
            {
                Note(error);
                _settingsDocument = null;
            }
            _autostart = AutostartService.ReadEnabled();
            _appInfo = await TryReadObjectAsync(() => _client!.GetAppInfoAsync());
            _elevated = await TryReadFlagAsync(() => _client!.GetAppElevatedAsync());

            RenderConnected(endpoint, status);
        }
        catch (Exception error)
        {
            // A core that is up but unresponsive is a different sentence from
            // one that never started; both are shown verbatim.
            ShowCoreDown(Loc.F("core.connectedButFailed", endpoint.Port, error.Message) + (error.InnerException is null ? "" : Loc.F("core.innerError", error.InnerException.Message)));
        }
    }

    /// <summary>
    /// Update the existing items in place instead of clear+add: a latency result
    /// already on a card must survive a refresh, and the selected row should not
    /// jump.
    /// </summary>
    private void MergeNodes(IReadOnlyList<NodeItem> incoming)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in incoming)
        {
            seen.Add(node.Id);
        }
        for (var index = _nodes.Count - 1; index >= 0; index--)
        {
            if (!seen.Contains(_nodes[index].Id))
            {
                _nodes.RemoveAt(index);
            }
        }
        foreach (var node in incoming)
        {
            var existing = _nodes.FirstOrDefault(item => item.Id == node.Id);
            if (existing is null)
            {
                _nodes.Add(node);
            }
            else
            {
                existing.CopyFrom(node);
            }
        }
    }

    /// <summary>
    /// Subscriptions and profiles have no per-row UI state worth preserving
    /// (a row's update result is either in the core's last_error or shown once
    /// as a notice), so replacing the contents is honest and simpler than an
    /// id-keyed merge.
    /// </summary>
    private static void ReplaceAll<T>(ObservableCollection<T> target, IReadOnlyList<T> incoming)
    {
        target.Clear();
        foreach (var item in incoming)
        {
            target.Add(item);
        }
    }

    /// <summary>
    /// Paint the bottom status bar from the last known state. Kept separate from
    /// RenderConnected so a language switch refreshes the three labels without
    /// re-rendering every page.
    /// </summary>
    private void ApplyStatusText()
    {
        if (_status is { } status)
        {
            // No 已连接/未连接 key in the catalog; the running/not-running pair is
            // the closest honest wording and is noted in the P3D report.
            StatusPillText.Text = "core " + Loc.T("common.running");
            string text = $"{Loc.T("home.control.engine")}：{status.EngineText} · {Loc.T("about.caps.proxy")}：{status.ProxyText}";
            if (status.Running && status.MixedPort > 0)
            {
                // Bare Loc.T("settings.mixedPortLabel") has no catalog key (settings.mixed is Loc.T("settings.mixed"));
                // kept literal and declared in the report.
                text += Loc.F("status.mixedSuffix", status.MixedPort);
            }
            StatusText.Text = text;
            if (_endpoint is { } endpoint)
            {
                EndpointText.Text = $"127.0.0.1:{endpoint.Port} · pid {endpoint.Pid}";
            }
            return;
        }

        StatusPillText.Text = Loc.T("common.stopped");
        StatusText.Text = _coreDownMessage ?? Loc.T("common.stopped");
        EndpointText.Text = CoreEndpoint.TryRead() is { } down
            ? $"127.0.0.1:{down.Port} · pid {down.Pid}"
            : Loc.T("core.noEndpoint");
    }

    private void RenderConnected(CoreEndpoint endpoint, CoreStatus status)
    {
        _endpoint = endpoint;
        _coreDownMessage = null;
        StatusPill.Classes.Set("accent", true);
        StatusPill.Classes.Set("danger", false);

        StatusDot.Classes.Set("ok", status.Running);
        StatusDot.Classes.Set("error", false);
        ApplyStatusText();
        _tray?.UpdateStatus(status.Running);
        // P4-S12: the tray check follows /status.node_id while a kernel runs and the
        // saved last_node_id otherwise, so a switch made here in the window shows
        // up in the tray on the next render (and the heartbeat keeps it right when
        // the window is hidden).
        _tray?.UpdateCurrentNode(TrayCurrentNodeId());
        _aboutView.SetCoreConnected(true);

        string? mode = status.Running && !string.IsNullOrEmpty(status.Mode) ? status.Mode : _mode;
        _homeView.Render(status, _nodes, mode, $"{CoreEndpoint.DefaultPath}（port {endpoint.Port}）");
        _nodesView.Render(status, _nodes);
        _subscriptionsView.Render(true, _subscriptions);
        _profilesView.Render(true, _profiles);
        _routingView.Render(true, _rules);
        _ruleSetsView.Render(true, _ruleSets, _geoAssets);
        _groupsView.Render(true, _groupRows, _nodes);
        _trafficView.Render(true, _trafficSample, _trafficHistory);
        _logsView.Render(true, status.Kind);

        if (_settingsDocument is { } document)
        {
            _settingsView.LoadDocument(document);
            _settingsView.SetAutostartHint(_autostart);
        }
        else
        {
            _settingsView.RenderDisconnected();
        }
        // P4-S1: the mode card and the stale bar are answered by /status, so they
        // are set even when the document failed to load (the mode line still
        // knows what the kernel is running).
        _settingsView.SetModeRun(status.Running ? status.Mode : null, status.Running);
        _settingsView.SetProxyStatus(_proxy, canRestore: _client is not null);
        if (_proxyError is { } proxyError)
        {
            // Verbatim: the core's sentence explains whether the token was
            // rejected or the registry could not be read.
            _settingsView.ShowProxyFailure(Loc.F("sysproxy.readFailed", proxyError));
        }
        UpdateStaleNotice(_settingsDocument, status);
        // The elevation line is answered by /elevate/app_elevated, not by the
        // settings document, so it is set even when the document failed to load.
        _settingsView.SetElevation(_elevated);
        if (_appInfo is { } info)
        {
            _aboutView.RenderAppInfo(info);
        }
        _aboutView.RenderElevated(_elevated);

        // P4-S5: the engine block and the preview button follow the core, so they
        // are refreshed with the rest of the page (kind + binary stats are cheap;
        // versions are cached in RefreshEngineInfoAsync).
        ApplyPreviewAvailability();
        _ = RefreshEngineInfoAsync();
        // P4-S9: the service state is cheap and read-only; refresh it on a slow
        // cadence so the card is filled when the page opens without querying the
        // SCM on every 2-second tick.
        if (DateTime.UtcNow - _serviceStateAt > TimeSpan.FromSeconds(10))
        {
            _ = RefreshServiceStateAsync();
        }

        // P4-S8: the document is now in hand — (re)register the four global
        // hotkeys from it. The signature guard skips the OS calls when nothing
        // changed, so a per-tick refresh does not churn registrations.
        RegisterHotkeysFromDocument(force: false);
    }

    private void ShowCoreDown(string message)
    {
        // Unreachable core means unknown engine state: neither tray engine entry
        // may be offered, and the node group says why it is empty.
        _tray?.UpdateStatus(null);
        _tray?.UpdateNodes(
            TrayNodeMenuBuilder.Build([], null),
            TrayNodeMenuBuilder.NodeErrorLabel(message));
        _aboutView.SetCoreConnected(false);
        _status = null;
        _endpoint = null;
        _coreDownMessage = message;
        _mode = null;
        _proxy = null;
        _settingsDocument = null;
        _autostart = null;
        _appInfo = null;
        _elevated = null;
        // Stale rows would look like live data; an empty list plus Loc.T("common.disconnected") is
        // the honest state.
        _nodes.Clear();
        _subscriptions.Clear();
        _profiles.Clear();
        _rules.Clear();
        _ruleSets.Clear();
        _geoAssets.Clear();
        _groupRows.Clear();
        _groups = [];
        _trafficSample = null;
        _trafficHistory = [];

        StatusPill.Classes.Set("accent", false);
        StatusPill.Classes.Set("danger", true);

        StatusDot.Classes.Set("ok", false);
        StatusDot.Classes.Set("error", true);
        ApplyStatusText();

        _homeView.Render(null, _nodes, null, null);
        _nodesView.Render(null, _nodes);
        _subscriptionsView.Render(false, _subscriptions);
        _profilesView.Render(false, _profiles);
        _routingView.SetGroups(false, [], message);
        _routingView.Render(false, _rules);
        _ruleSetsView.Render(false, _ruleSets, _geoAssets);
        _groupsView.Render(false, _groupRows, _nodes);
        _trafficView.Render(false, null, _trafficHistory);
        _trafficView.StopAuto();
        _logsView.Render(false, null);
        _logsView.StopFollow();

        _settingsView.RenderDisconnected();
        // A dead core cannot know the registry, so the proxy card and the stale
        // bar must not keep the last answers they got — that would read as live.
        _settingsView.SetProxyStatus(null, canRestore: false);
        _settingsView.ShowStale([]);
        _settingsView.SetModeRun(null, kernelRunning: false);
        _settingsView.SetElevation(null);
        _aboutView.RenderElevated(null);
    }

    /// <summary>An optional read: a failure is logged and reported as "no answer".</summary>
    private static async Task<bool?> TryReadFlagAsync(Func<Task<bool>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception error)
        {
            Note(error);
            return null;
        }
    }

    private static async Task<T?> TryReadObjectAsync<T>(Func<Task<T>> read)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception error)
        {
            Note(error);
            return null;
        }
    }

    // ---- settings / about actions ----------------------------------------

    /// <summary>
    /// Write the whole document, then re-read it from the core and show that
    /// read-back plus the effective ports. A 400 arrives as
    /// <see cref="CoreException"/> whose Message is the core's own sentence, and
    /// that sentence is shown as-is.
    /// </summary>
    private async Task SaveSettingsAsync(JsonObject document)
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        string? previousLanguage = _settingsDocument is { } before
            ? SettingsDocument.Str(before, "language", "zh")
            : null;

        _settingsView.SetBusy(true);
        try
        {
            JsonObject saved = await client.SaveSettingsAsync(document, null);

            // The shell's 「开机自启」 switch owns its own `X-Matrix Desktop`
            // value pointing at this program; it never writes the core's
            // `auto_start`. The core's plain `X-Matrix` value belongs to the
            // Tauri build, and the save only touches it if that field changed —
            // which it cannot from here, because the payload keeps the value the
            // core sent. So a shell save leaves the core's entry exactly as is.
            bool autostartWanted = _settingsView.AutoStartWanted;
            bool autostartWritten = AutostartService.TrySetEnabled(autostartWanted, out string autostartError);
            if (!autostartWritten)
            {
                Log($"开机自启注册表未写入：{autostartError}");
            }
            string? autostartValue = autostartWritten ? AutostartService.ReadValue() : null;

            // save_settings persists the whole document; set_language also makes
            // the running process adopt the language, so it is called only when
            // the value actually changed.
            string language = SettingsDocument.Str(saved, "language", "zh");
            if (!string.Equals(previousLanguage, language, StringComparison.Ordinal))
            {
                try
                {
                    await client.SetLanguageAsync(language);
                }
                catch (Exception error)
                {
                    Note(error);
                }
            }

            _settingsDocument = saved;
            _settingsView.LoadDocument(saved);
            _settingsView.LoadAccent(_accent);
            // lite_mode is shell-side work even though the flag lives in the core's
            // document: apply the transition here, where the timers are.
            bool liteWanted = SettingsDocument.Flag(saved, "lite_mode", fallback: false);
            if (liteWanted != _liteMode)
            {
                ApplyLiteMode(liteWanted);
            }
            else if (liteWanted)
            {
                // Saving again while lite stays on still trims once more: the point
                // of the switch is the memory, not a one-off gesture.
                TrimWorkingSet(Loc.T("common.save"));
            }
            _autostart = AutostartService.ReadEnabled();
            _settingsView.SetAutostartHint(_autostart);
            _mode = SettingsDocument.Str(saved, "mode", "rule");

            // save_settings takes or releases the system proxy at once when those
            // fields changed, so the registry line is re-read instead of being
            // left at the pre-save answer.
            try
            {
                _proxy = await client.GetSystemProxyStatusAsync();
                _proxyError = null;
            }
            catch (Exception error)
            {
                Note(error);
                _proxyError = error.Message;
            }
            _settingsView.SetProxyStatus(_proxy, canRestore: true);
            if (_proxyError is { } saveProxyError)
            {
                _settingsView.ShowProxyFailure(Loc.F("sysproxy.readFailed", saveProxyError));
            }
            // 已保存 ≠ 已生效: /status is the kernel that is still up, and this is
            // where the difference turns into a list under the save row.
            //
            // Re-read it first: the cached answer can be minutes old (a kernel
            // started from the tray or through the API never told this page), and
            // comparing against a stale answer leaves the list empty while the
            // saved settings and the live kernel really do disagree.
            try
            {
                _status = await client.GetStatusAsync();
            }
            catch (Exception error)
            {
                Note(error);
            }
            _settingsView.SetModeRun(_mode, _status?.Running ?? false);
            UpdateStaleNotice(saved, _status);

            int mixed = SettingsDocument.Int(saved, "mixed_port", 0);
            int http = SettingsDocument.Int(saved, "http_port", 0);
            int socks = SettingsDocument.Int(saved, "socks_port", 0);
            int effectiveHttp = http == 0 ? mixed : http;
            int effectiveSocks = socks == 0 ? mixed : socks;
            _settingsView.ShowSaved(
                Loc.T("settings.savedHeader")
                + $"mixed_port={mixed}、system_proxy={SettingsDocument.Flag(saved, "system_proxy", false)}、"
                + $"log_level={SettingsDocument.Str(saved, "log_level", "warn")}、"
                + $"lite_mode={SettingsDocument.Flag(saved, "lite_mode", false)}、"
                + $"test_timeout_ms={SettingsDocument.Int(saved, "test_timeout_ms", 0)}、"
                + $"dns_servers=\"{SettingsDocument.Str(saved, "dns_servers", string.Empty)}\"；"
                + Loc.F("settings.savedPorts", mixed, effectiveHttp, effectiveSocks)
                + Loc.T("settings.savedAutostart")
                + (autostartWritten
                    ? Loc.F("settings.savedAutostartWritten", AutostartService.RunKeyPath, AutostartService.ValueName, autostartValue ?? Loc.T("common.emptyValue"))
                    : Loc.F("settings.savedAutostartFailed", AutostartService.RunKeyPath, AutostartService.ValueName, autostartError))
                + Loc.F("settings.savedAutoStart", SettingsDocument.Flag(saved, "auto_start", false)));
            // P4-S8: the user just edited chords — re-register from the saved
            // document (forced, since the string compare may not see a swap of
            // two identical-looking values); hints show 已注册 or the real reason.
            RegisterHotkeysFromDocument(force: true);
        }
        catch (CoreException error)
        {
            // Verbatim: the Rust side wrote this sentence for a person to read.
            // When the sentence names the offending key or token, the same text is
            // also pinned under the matching hotkey box, so the user does not have
            // to guess which of the four is wrong. It is never reworded.
            _settingsView.ShowHotkeyIssue(error.Message);
            _settingsView.ShowNotice(error.Message, true);
            // P4-S8: core refused the document (usually a bad chord or a duplicate),
            // so it was never stored. Still register from what the user submitted:
            // the bad one is refused with its own sentence, the good ones register,
            // and both hints and shell.log reflect exactly what was typed.
            Log($"热键：保存设置被 core 拒绝，按提交的内容重注册：{error.Message}");
            RegisterHotkeysFrom(document, force: true);
        }
        catch (Exception error)
        {
            Note(error);
            _settingsView.ShowNotice(Loc.F("settings.saveFailed", error.Message), true);
        }
        finally
        {
            _settingsView.SetBusy(false);
        }
    }

    private async Task ReloadSettingsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.RenderDisconnected();
            _settingsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        _settingsView.SetBusy(true);
        try
        {
            JsonObject document = await client.GetSettingsAsync();
            _settingsDocument = document;
            _settingsView.LoadDocument(document);
            _settingsView.LoadAccent(_accent);
            // A re-read can also reveal a lite_mode that moved behind the shell's
            // back (the JSON file is editable); keep the timers in step with it.
            bool liteStored = SettingsDocument.Flag(document, "lite_mode", fallback: false);
            if (liteStored != _liteMode)
            {
                ApplyLiteMode(liteStored);
            }
            _autostart = AutostartService.ReadEnabled();
            _settingsView.SetAutostartHint(_autostart);
            _settingsView.ShowSaved(Loc.T("settings.reloaded"));
            // P4-S8: the reloaded document may carry different chords; re-apply.
            RegisterHotkeysFromDocument(force: true);
        }
        catch (CoreException error)
        {
            _settingsView.ShowNotice(error.Message, true);
        }
        catch (Exception error)
        {
            Note(error);
            _settingsView.ShowNotice(Loc.F("settings.reloadFailed", error.Message), true);
        }
        finally
        {
            _settingsView.SetBusy(false);
        }
    }

    // ---- P4-S1: apply saved settings / give the proxy back ----------------

    /// <summary>
    /// Restart the kernel so the stored document takes effect. The mode, the
    /// ports and the routing all go into the kernel config at start, so this is
    /// the only way "saved" becomes "running" without stopping by hand.
    /// </summary>
    private async Task ApplySavedSettingsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }

        // This button means "restart the kernel I am looking at, with the settings I
        // just saved" - not "switch node". So the node the kernel already runs wins;
        // merely browsing another node on the node page must not redirect the
        // restart onto it. The node page's selection and then last_node_id are only
        // fallbacks for "the kernel is not running / never started".
        string? nodeId = _status is { Running: true, NodeId: { Length: > 0 } live } ? live : null;
        if (string.IsNullOrEmpty(nodeId))
        {
            nodeId = _nodesView.SelectedNode?.Id;
        }
        if (string.IsNullOrEmpty(nodeId) && _settingsDocument is { } document)
        {
            string stored = SettingsDocument.Str(document, "last_node_id", string.Empty);
            nodeId = stored.Length > 0 ? stored : null;
        }
        if (nodeId is null)
        {
            _settingsView.ShowNotice(Loc.T("settings.noNodeForRestart"), true);
            return;
        }

        // Keep the engine kind the kernel was started with when the node is the
        // one already running; otherwise honour the node page's kind selection.
        bool sameNode = string.Equals(nodeId, _status?.NodeId, StringComparison.Ordinal);
        string kind = sameNode && _status is { Kind: { Length: > 0 } runningKind }
            ? runningKind
            : _nodesView.EngineKind;

        _settingsView.SetBusy(true);
        try
        {
            CoreStatus applied = await client.EngineApplyAsync(nodeId, kind);
            _status = applied;
            // A full refresh re-reads the document, /status and the proxy block.
            // It is also what makes the stale bar disappear on its own: the new
            // kernel is started from the stored settings, so the list is empty.
            await RefreshAsync();
            _settingsView.ShowSaved(
                Loc.F("settings.restarted", applied.KindLabel, applied.NodeName ?? nodeId, applied.Pid)
                + Loc.F("settings.restartedMode", CoreStatus.ModeLabel(applied.Mode))
                + Loc.T("settings.restartedSource"));
        }
        catch (CoreException error)
        {
            _settingsView.ShowNotice(error.Message, true);
        }
        catch (Exception error)
        {
            Note(error);
            _settingsView.ShowNotice(Loc.F("settings.restartFailed", error.Message), true);
        }
        finally
        {
            _settingsView.SetBusy(false);
        }
    }

    /// <summary>
    /// Give the Windows proxy back through the core (it owns the registry write
    /// and its snapshot). The message is built from the state the core read back
    /// after the call, so "已还原" is only said when the proxy really is gone.
    /// </summary>
    private async Task RestoreSystemProxyAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowNotice(Loc.T("settings.sysproxy.coreDownRestore"), true);
            return;
        }

        bool held = _proxy?.Active == true;
        SystemProxyInfo? before = _proxy;
        _settingsView.SetBusy(true);
        try
        {
            SystemProxyInfo after = await client.DisableSystemProxyAsync();
            _proxy = after;
            if (_status is { } status)
            {
                _status = status with { Proxy = new ProxyStatus(after.Active, after.Enabled, after.Server) };
            }
            await RefreshAsync();
            SystemProxyInfo final = _proxy ?? after;
            // Four outcomes, four sentences. The old wording had three, and told
            // a person whose machine was still pointed at a dead port that
            // nothing had been touched.
            string head;
            if (final.Active)
            {
                head = Loc.T("sysproxy.stillTaken");
            }
            else if (before is { Enabled: true } && !final.Enabled)
            {
                head = before.SnapshotPresent && held
                    ? Loc.T("sysproxy.restored")
                    : Loc.F("sysproxy.clearedStale", before.Server)
                        + Loc.T("sysproxy.clearedWhy");
            }
            else if (before is { Enabled: false } && !final.Enabled)
            {
                head = Loc.T("sysproxy.wasOff");
            }
            else
            {
                head = final.Enabled
                    ? Loc.F("sysproxy.notOurs", final.Server)
                    : Loc.T("sysproxy.released");
            }
            string tail =
                Loc.F("sysproxy.readback", (final.Active ? Loc.T("common.yes") : Loc.T("common.no")), (final.Enabled ? Loc.T("common.on") : Loc.T("common.off")))
                + Loc.F("sysproxy.server", string.IsNullOrEmpty(final.Server) ? Loc.T("common.emptyValue") : final.Server);
            _settingsView.ShowSaved(head + tail);
        }
        catch (CoreException error)
        {
            _settingsView.ShowNotice(error.Message, true);
            _settingsView.ShowProxyFailure(error.Message);
        }
        catch (Exception error)
        {
            Note(error);
            _settingsView.ShowNotice(Loc.F("sysproxy.restoreFailed", error.Message), true);
            _settingsView.ShowProxyFailure(error.Message);
        }
        finally
        {
            _settingsView.SetBusy(false);
        }
    }

    /// <summary>
    /// The fields whose stored value the running kernel does not have yet.
    /// Mirrors src/views/SettingsView.vue (the Vue page's stale list) item for
    /// item, including the two rules that are easy to get wrong: a zero
    /// http_port/socks_port means "follow mixed" and is resolved before
    /// comparing, and test_url does not exist on Xray at all.
    /// </summary>
    private void UpdateStaleNotice(JsonObject? saved, CoreStatus? status)
    {
        if (saved is null || status is not { Running: true })
        {
            _settingsView.ShowStale([]);
            return;
        }

        var items = new List<string>();
        if (!string.Equals(SettingsDocument.Str(saved, "mode", "rule"), status.Mode, StringComparison.Ordinal))
        {
            items.Add(Loc.T("settings.stale.itemMode"));
        }

        int mixed = SettingsDocument.Int(saved, "mixed_port", 0);
        int savedHttp = SettingsDocument.Int(saved, "http_port", 0);
        int savedSocks = SettingsDocument.Int(saved, "socks_port", 0);
        if (savedHttp == 0)
        {
            savedHttp = mixed;
        }
        if (savedSocks == 0)
        {
            savedSocks = mixed;
        }
        if (mixed != status.MixedPort
            || SettingsDocument.Int(saved, "api_port", 0) != status.Runtime.ApiPort
            || savedHttp != status.Runtime.HttpPort
            || savedSocks != status.Runtime.SocksPort)
        {
            items.Add(Loc.T("settings.stale.itemPorts"));
        }

        if (!string.Equals(
                SettingsDocument.Str(saved, "log_level", "warn"),
                status.Runtime.LogLevel,
                StringComparison.Ordinal))
        {
            items.Add(Loc.T("settings.stale.itemLog"));
        }
        if (SettingsDocument.Flag(saved, "allow_lan", false) != status.Runtime.AllowLan)
        {
            items.Add(Loc.T("settings.stale.itemLan"));
        }

        bool mux = SettingsDocument.Flag(saved, "mux_enabled", false);
        if (mux != status.Runtime.MuxEnabled
            || (mux && SettingsDocument.Int(saved, "mux_concurrency", 0) != status.Runtime.MuxConcurrency))
        {
            items.Add(Loc.T("settings.stale.itemMux"));
        }

        bool fragment = SettingsDocument.Flag(saved, "fragment_enabled", false);
        if (fragment != status.Runtime.FragmentEnabled
            || (fragment
                && (!string.Equals(
                        SettingsDocument.Str(saved, "fragment_length", string.Empty),
                        status.Runtime.FragmentLength,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        SettingsDocument.Str(saved, "fragment_interval", string.Empty),
                        status.Runtime.FragmentInterval,
                        StringComparison.Ordinal))))
        {
            items.Add(Loc.T("settings.stale.itemFragment"));
        }

        if (!string.Equals(
                NormalizeDns(SettingsDocument.Str(saved, "dns_servers", string.Empty)),
                NormalizeDns(status.Runtime.DnsServers),
                StringComparison.Ordinal))
        {
            items.Add(Loc.T("settings.stale.itemDns"));
        }

        // Xray has no test_url, so comparing it there would report a difference
        // that a restart cannot fix — the one thing this bar must never do.
        if (status.Kind == "sing-box"
            && !string.Equals(
                SettingsDocument.Str(saved, "test_url", string.Empty),
                status.Runtime.TestUrl,
                StringComparison.Ordinal))
        {
            items.Add(Loc.T("settings.stale.itemTestUrl"));
        }

        _settingsView.ShowStale(items);
    }

    /// <summary>The same list-of-names normalization the core and the Vue page use.</summary>
    private static string NormalizeDns(string raw)
    {
        var parts = new List<string>();
        foreach (string piece in raw.Split(','))
        {
            string trimmed = piece.Trim();
            if (trimmed.Length > 0)
            {
                parts.Add(trimmed);
            }
        }
        return string.Join(',', parts);
    }

    private async Task CheckUpdateAsync()
    {
        var client = _client;
        if (client is null)
        {
            _aboutView.ShowUpdateError(Loc.T("about.update.coreDown"));
            return;
        }
        try
        {
            UpdateStatus status = await client.CheckUpdateAsync();
            _aboutView.RenderUpdate(status);
        }
        catch (CoreException error)
        {
            _aboutView.ShowUpdateError(error.Message);
        }
        catch (Exception error)
        {
            Note(error);
            _aboutView.ShowUpdateError(Loc.T("about.update.failed").Replace("{reason}", error.Message));
        }
    }

    private async Task ProbeExitIpAsync()
    {
        var client = _client;
        if (client is null)
        {
            _aboutView.ShowExitIpError(Loc.T("about.exitIp.coreDown"));
            return;
        }
        try
        {
            ExitIp exit = await client.GetExitIpAsync();
            _aboutView.RenderExitIp(exit);
        }
        catch (CoreException error)
        {
            // 「出口 IP 都问不到：…」 is the core's answer; show it whole.
            _aboutView.ShowExitIpError(error.Message);
        }
        catch (Exception error)
        {
            Note(error);
            _aboutView.ShowExitIpError(Loc.F("about.exitIp.failed", error.Message));
        }
    }

    /// <summary>
    /// P4-S12: build and write the About page's diagnostics package.
    ///
    /// <para>
    /// Every entry is read here and packaged by <see cref="DiagnosticsPackage"/>
    /// (which owns the manifest, the 200-line/500-character tail, the scrubbing and
    /// the zip). The update answer is given a 20-second budget: it reaches GitHub
    /// on the slow pool, and a package must not sit behind a download; a timeout is
    /// recorded in <c>version.txt</c> instead of failing the export.
    /// </para>
    /// </summary>
    private async Task ExportDiagnosticsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _aboutView.ShowDiagnosticsResult(Loc.T("about.diagnostics.zip.needCore"), true);
            return;
        }

        try
        {
            string appInfoJson = await client.GetAppInfoJsonAsync();
            JsonObject settings = _settingsDocument ?? await client.GetSettingsAsync();
            // GET /nodes is the core's public projection (id, name, protocol, host,
            // port); list_nodes would work too but that document carries uuid and
            // password, and nothing in a diagnostics package needs them.
            List<NodeItem> listed = await client.GetNodesAsync();

            var nodes = listed
                .Select(node => new DiagnosticsNode(
                    node.Name,
                    node.Protocol,
                    node.Host,
                    node.Port))
                .ToList();

            string? current = null;
            string? latest = null;
            bool? hasUpdate = null;
            string? updateError = null;
            try
            {
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                UpdateStatus update = await client.CheckUpdateAsync(budget.Token);
                current = update.Current;
                latest = update.Latest;
                hasUpdate = update.HasUpdate;
            }
            catch (Exception error)
            {
                Note(error);
                updateError = error is OperationCanceledException
                    ? Loc.T("about.update.timeout")
                    : error.Message;
            }

            string dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "com.xmatrix.client");
            string logsDir = Path.Combine(dataDir, "logs");
            var snapshot = new DiagnosticsSnapshot(
                AppInfoJson: appInfoJson,
                UpdateCurrent: current,
                UpdateLatest: latest,
                HasUpdate: hasUpdate,
                CheckUpdateError: updateError,
                SettingsJson: settings.ToJsonString(),
                Nodes: nodes,
                XrayLog: ReadLogOrNull(Path.Combine(logsDir, "xray.log")),
                SingBoxLog: ReadLogOrNull(Path.Combine(logsDir, "sing-box.log")),
                CoreOutLog: ReadLogOrNull(Path.Combine(logsDir, "core.out.log")),
                ShellLog: ReadLogOrNull(Path.Combine(AppContext.BaseDirectory, "shell.log")),
                ExportedAt: DateTimeOffset.Now);

            IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(snapshot);

            string? path = await _aboutView.AskSavePathAsync();
            if (path is null)
            {
                Log("诊断包：用户取消了保存，没有写任何文件。");
                _aboutView.ShowDiagnosticsResult(Loc.T("about.diagnostics.zip.cancelled"), false);
                return;
            }

            DiagnosticsPackage.WriteZip(path, entries);
            long bytes = new FileInfo(path).Length;
            string sentence = Loc.T("about.diagnostics.zip.saved")
                .Replace("{path}", path)
                .Replace("{bytes}", bytes.ToString(CultureInfo.InvariantCulture));
            _aboutView.ShowDiagnosticsResult(sentence, false);
            Log($"诊断包已导出：{path}（{bytes} 字节，{entries.Count} 个条目）");
        }
        catch (Exception error)
        {
            Note(error);
            _aboutView.ShowDiagnosticsResult(
                Loc.T("about.diagnostics.zip.failed").Replace("{error}", error.Message),
                true);
        }
        finally
        {
            _aboutView.SetDiagnosticsBusy(false);
        }
    }

    /// <summary>A log the package wants; missing or unreadable is "no file" for packaging.</summary>
    private static string? ReadLogOrNull(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception error)
        {
            Log($"诊断包：读不了日志 {path} — {error.GetType().Name}: {error.Message}");
            return null;
        }
    }

    private async Task StartSelectedAsync()
    {
        var node = _nodesView.SelectedNode ?? _nodes.FirstOrDefault();
        if (node is null)
        {
            StatusText.Text = Loc.T("home.noNode");
            return;
        }
        await StartNodeAsync(node);
    }

    private async Task StartNodeAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("common.coreDownFirstRefresh");
            return;
        }
        var kind = _nodesView.EngineKind;
        await RunBusyAsync(
            Loc.F("home.starting", node.Name, (kind == "sing-box" ? "sing-box" : "Xray")),
            async () => await client.StartAsync(node.Id, kind));
    }

    private async Task StopEngineAsync()
    {
        var client = _client;
        if (client is null)
        {
            return;
        }
        await RunBusyAsync(Loc.T("home.stopping"), async () => await client.StopAsync());
    }

    // ---- proxy groups ------------------------------------------------------

    /// <summary>
    /// Rebuild the card rows from the raw group list. The core only stores node
    /// ids, so names are resolved here. A Select group with `selected == null`
    /// uses its first member (that is what the core's own runtime does).
    /// </summary>
    private void RebuildGroupRows()
    {
        var byId = new Dictionary<string, NodeItem>(StringComparer.Ordinal);
        foreach (var node in _nodes)
        {
            byId[node.Id] = node;
        }

        _groupRows.Clear();
        foreach (var group in _groups)
        {
            string? current = group.Selected;
            if (current is null && group.Members.Count > 0)
            {
                current = group.Members[0];
            }

            var members = new List<GroupMember>(group.Members.Count);
            foreach (var id in group.Members)
            {
                members.Add(new GroupMember
                {
                    GroupId = group.Id,
                    Id = id,
                    Name = byId.TryGetValue(id, out var node) ? node.Name : Loc.F("home.nodeDeleted", id),
                    IsCurrent = id == current,
                });
            }
            _groupRows.Add(new GroupRow { Group = group, Members = members });
        }
    }

    private async Task CreateGroupAsync(GroupDraft draft)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        if (_busy)
        {
            return;
        }
        _busy = true;
        _groupsView.SetBusy(true);
        StatusText.Text = Loc.T("groups.status.creating");
        try
        {
            var group = new ProxyGroup
            {
                Id = "group-" + Guid.NewGuid().ToString("N")[..8],
                Name = draft.Name,
                Enabled = true,
                Kind = draft.Kind,
                Members = draft.Members.ToList(),
                Selected = draft.Members.Count > 0 ? draft.Members[0] : null,
            };
            _groups = await client.UpsertGroupAsync(group);
            RebuildGroupRows();
            _groupsView.CloseEditor();
            await RefreshAsync();
            _groupsView.ShowNotice(Loc.F("groups.status.created", draft.Name, ProxyGroup.KindLabelOf(draft.Kind), draft.Members.Count), false);
        }
        catch (Exception error)
        {
            Log($"新建策略组失败：{error.GetType().Name}: {error.Message}");
            _groupsView.ShowEditorError(error.Message);
        }
        finally
        {
            _busy = false;
            _groupsView.SetBusy(false);
        }
    }

    private async Task UpdateGroupAsync(GroupDraft draft)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        if (_busy || draft.Id is not { } id)
        {
            return;
        }

        // upsert replaces the whole row, so carry over the flags the editor does
        // not expose; a stale `selected` that is no longer a member is dropped
        // (the core rejects it otherwise).
        var existing = _groups.FirstOrDefault(group => group.Id == id);
        string? selected = existing?.Selected is { } sel && draft.Members.Contains(sel)
            ? sel
            : draft.Members.FirstOrDefault();

        _busy = true;
        _groupsView.SetBusy(true);
        StatusText.Text = Loc.T("groups.status.saving");
        try
        {
            var group = new ProxyGroup
            {
                Id = id,
                Name = draft.Name,
                Enabled = existing?.Enabled ?? true,
                Kind = draft.Kind,
                Members = draft.Members.ToList(),
                Selected = selected,
            };
            _groups = await client.UpsertGroupAsync(group);
            RebuildGroupRows();
            _groupsView.CloseEditor();
            await RefreshAsync();
            _groupsView.ShowNotice(Loc.F("groups.status.saved", draft.Name), false);
        }
        catch (Exception error)
        {
            Log($"保存策略组失败：{error.GetType().Name}: {error.Message}");
            _groupsView.ShowEditorError(error.Message);
        }
        finally
        {
            _busy = false;
            _groupsView.SetBusy(false);
        }
    }

    private async Task ToggleGroupAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        string name = _groups.FirstOrDefault(group => group.Id == id)?.Name ?? id;
        try
        {
            _groups = await client.ToggleGroupAsync(id);
            RebuildGroupRows();
            _groupsView.Render(true, _groupRows, _nodes);
            _groupsView.ShowNotice(Loc.F("groups.status.toggled", name), false);
        }
        catch (Exception error)
        {
            Log($"切换策略组失败：{error.GetType().Name}: {error.Message}");
            _groupsView.ShowNotice(Loc.F("common.switchFailed", error.Message), true);
        }
    }

    private async Task SelectGroupMemberAsync(string groupId, string nodeId)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        string groupName = _groups.FirstOrDefault(group => group.Id == groupId)?.Name ?? groupId;
        string nodeName = _nodes.FirstOrDefault(node => node.Id == nodeId)?.Name ?? nodeId;
        try
        {
            _groups = await client.SelectGroupMemberAsync(groupId, nodeId);
            RebuildGroupRows();
            _groupsView.Render(true, _groupRows, _nodes);
            _groupsView.ShowNotice(Loc.F("groups.status.exitSet", groupName, nodeName), false);
        }
        catch (Exception error)
        {
            Log($"切换成员失败：{error.GetType().Name}: {error.Message}");
            _groupsView.ShowNotice(Loc.F("groups.status.exitFailed", error.Message), true);
        }
    }

    /// <summary>
    /// Ask the kernel for one whole-group delay. The core answers a single u32
    /// for the group's outbound — it does not probe members individually — so the
    /// sentence says so and never pretends to be per-node telemetry.
    /// </summary>
    private async Task ProbeGroupDelayAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        string name = _groups.FirstOrDefault(group => group.Id == id)?.Name ?? id;
        StatusText.Text = Loc.F("groups.status.testing", name);
        try
        {
            int milliseconds = await client.GroupDelayAsync(id);
            _groupsView.ShowNotice(Loc.F("groups.status.delayDetail", name, milliseconds), false);
            StatusText.Text = Loc.F("groups.status.delay", name, milliseconds);
        }
        catch (Exception error)
        {
            Log($"测组延迟失败：{error.GetType().Name}: {error.Message}");
            _groupsView.ShowNotice(Loc.F("groups.status.delayFailed", error.Message), true);
            StatusText.Text = Loc.F("groups.status.delayError", error.Message);
        }
    }

    private async Task DeleteGroupAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _groupsView.ShowNotice(Loc.T("common.coreDownFirstRefresh"), true);
            return;
        }
        string name = _groups.FirstOrDefault(group => group.Id == id)?.Name ?? id;
        try
        {
            _groups = await client.DeleteGroupAsync(id);
            RebuildGroupRows();
            _groupsView.CloseConfirm();
            await RefreshAsync();
            _groupsView.ShowNotice(Loc.F("groups.status.deleted", name), false);
        }
        catch (Exception error)
        {
            Log($"删除策略组失败：{error.GetType().Name}: {error.Message}");
            _groupsView.CloseConfirm();
            _groupsView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
        }
    }

    // ---- connections & traffic --------------------------------------------

    private async Task LoadTrafficSnapshotAsync(CoreClient client)
    {
        try
        {
            _trafficSample = await client.GetTrafficSampleAsync();
        }
        catch (Exception error)
        {
            Note(error);
            _trafficSample = null;
        }
        try
        {
            _trafficHistory = await client.GetTrafficHistoryAsync(60);
        }
        catch (Exception error)
        {
            Note(error);
            _trafficHistory = [];
        }
    }

    private async Task RefreshTrafficAsync()
    {
        var client = _client;
        if (client is null)
        {
            _trafficSample = null;
            _trafficView.Render(false, null, _trafficHistory);
            return;
        }
        await LoadTrafficSnapshotAsync(client);
        _trafficView.Render(true, _trafficSample, _trafficHistory);
    }

    private async Task CloseConnectionAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _trafficView.ShowNotice(Loc.T("traffic.status.coreDownClose"), true);
            return;
        }
        try
        {
            await client.CloseConnectionAsync(id);
            await RefreshTrafficAsync();
            _trafficView.ShowNotice(Loc.T("traffic.status.closed"), false);
        }
        catch (Exception error)
        {
            Log($"断开连接失败：{error.GetType().Name}: {error.Message}");
            _trafficView.ShowNotice(Loc.F("traffic.status.closeFailed", error.Message), true);
        }
    }

    private async Task CloseAllConnectionsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _trafficView.ShowNotice(Loc.T("traffic.status.coreDownClose"), true);
            return;
        }
        var ids = _trafficSample?.Connections.Select(item => item.Id).ToList() ?? [];
        if (ids.Count == 0)
        {
            _trafficView.ShowNotice(Loc.T("traffic.status.noneToClose"), true);
            return;
        }
        try
        {
            await client.CloseConnectionsAsync(ids);
            await RefreshTrafficAsync();
            _trafficView.ShowNotice(Loc.F("traffic.status.closeAll", ids.Count), false);
        }
        catch (Exception error)
        {
            Log($"断开全部失败：{error.GetType().Name}: {error.Message}");
            _trafficView.ShowNotice(Loc.F("traffic.status.closeAllFailed", error.Message), true);
        }
    }

    private async Task ClearTrafficHistoryAsync()
    {
        var client = _client;
        if (client is null)
        {
            _trafficView.ShowNotice(Loc.T("traffic.status.coreDownClear"), true);
            return;
        }
        try
        {
            await client.ClearTrafficHistoryAsync();
            await RefreshTrafficAsync();
            _trafficView.ShowNotice(Loc.T("traffic.status.historyCleared"), false);
        }
        catch (Exception error)
        {
            Log($"清空流量历史失败：{error.GetType().Name}: {error.Message}");
            _trafficView.ShowNotice(Loc.F("traffic.status.clearFailed", error.Message), true);
        }
    }

    // ---- engine logs -------------------------------------------------------

    private async Task LoadLogTailAsync(string kind, int lines)
    {
        var client = _client;
        if (client is null)
        {
            _logsView.ShowNotice(Loc.T("logs.error.coreDown"), true);
            return;
        }
        try
        {
            string text = await client.GetLogTailAsync(kind, lines);
            _logsView.SetTail(text, lines);
        }
        catch (Exception error)
        {
            Log($"读日志失败：{error.GetType().Name}: {error.Message}");
            _logsView.ShowNotice(Loc.F("logs.status.readFailed", error.Message), true);
        }
    }

    private async Task LoadLogDeltaAsync(string kind, double since)
    {
        var client = _client;
        if (client is null)
        {
            _logsView.StopFollow();
            _logsView.ShowNotice(Loc.T("logs.error.coreDown"), true);
            return;
        }
        try
        {
            var delta = await client.GetLogDeltaAsync(kind, since);
            _logsView.AppendDelta(delta);
        }
        catch (Exception error)
        {
            Log($"追尾日志失败：{error.GetType().Name}: {error.Message}");
            _logsView.StopFollow();
            _logsView.ShowNotice(Loc.F("logs.status.tailFailed", error.Message), true);
        }
    }

    private async Task ClearLogAsync(string kind)
    {
        var client = _client;
        if (client is null)
        {
            _logsView.ShowNotice(Loc.T("logs.status.coreDown"), true);
            return;
        }
        try
        {
            await client.ClearLogAsync(kind);
            _logsView.ClearLocal();
            _logsView.ShowNotice(Loc.F("logs.status.cleared", kind), false);
        }
        catch (Exception error)
        {
            Log($"清空日志失败：{error.GetType().Name}: {error.Message}");
            _logsView.ShowNotice(Loc.F("traffic.status.clearFailed", error.Message), true);
        }
    }

    // ---- subscriptions -----------------------------------------------------

    /// <summary>
    /// One save button for both modes.
    ///
    /// Edit: the draft is a clone of the list row, so the whole record travels
    /// back untouched apart from the fields the user changed — `upsert` replaces
    /// the row wholesale and would otherwise blank `node_count` / quota /
    /// `last_error` / `rename_prefix`. A validation failure is the core's own
    /// sentence, shown on `sub-error`; the core rejected the write, so nothing
    /// is persisted and the list keeps its old row.
    ///
    /// Create: `create_subscription` only takes name + url and makes the core's
    /// defaults. If the dialog also set prefix / regexes / interval / disabled,
    /// one whole-row upsert built from the *created* row applies them, and a
    /// failure there deletes the half-made row again so the list never carries a
    /// subscription whose settings did not take.
    /// </summary>
    private async Task SaveSubscriptionAsync(SubscriptionItem draft, bool isNew)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowEditorError(Loc.T("sub.status.coreDownList"));
            return;
        }

        if (!isNew)
        {
            bool filtersChanged = !string.Equals(
                    _subscriptions.FirstOrDefault(row => row.Id == draft.Id)?.RenamePrefix,
                    draft.RenamePrefix,
                    StringComparison.Ordinal)
                || !string.Equals(
                    _subscriptions.FirstOrDefault(row => row.Id == draft.Id)?.Include,
                    draft.Include,
                    StringComparison.Ordinal)
                || !string.Equals(
                    _subscriptions.FirstOrDefault(row => row.Id == draft.Id)?.Exclude,
                    draft.Exclude,
                    StringComparison.Ordinal);
            try
            {
                await client.UpsertSubscriptionAsync(draft);
            }
            catch (Exception error)
            {
                // Core's `validate()` rejected it (bad name/url/Rust regex) and
                // did not write the store. Show its sentence, leave the form open.
                Log($"保存订阅失败 {draft.Name}：{error.GetType().Name}: {error.Message}");
                _subscriptionsView.ShowEditorError(error.Message);
                return;
            }
            _subscriptionsView.CloseEditor();
            await RefreshAsync();
            string saved = Loc.F("sub.status.saved", draft.Name);
            if (filtersChanged)
            {
                saved += Loc.T("sub.status.saveNote");
            }
            _subscriptionsView.ShowNotice(saved, false);
            return;
        }

        var known = _subscriptions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        List<SubscriptionItem> list;
        try
        {
            list = await client.CreateSubscriptionAsync(draft.Name, draft.Url);
        }
        catch (Exception error)
        {
            Log($"新建订阅失败：{error.GetType().Name}: {error.Message}");
            _subscriptionsView.ShowEditorError(error.Message);
            return;
        }
        SubscriptionItem? created = list.FirstOrDefault(item => !known.Contains(item.Id));
        if (created is null)
        {
            _subscriptionsView.CloseEditor();
            await RefreshAsync();
            _subscriptionsView.ShowNotice(Loc.T("sub.status.createdMissing"), true);
            return;
        }

        bool needsUpsert =
            !string.Equals(created.RenamePrefix, draft.RenamePrefix, StringComparison.Ordinal)
            || !string.Equals(created.Include, draft.Include, StringComparison.Ordinal)
            || !string.Equals(created.Exclude, draft.Exclude, StringComparison.Ordinal)
            || created.Enabled != draft.Enabled
            || created.UpdateIntervalMinutes != draft.UpdateIntervalMinutes;
        if (needsUpsert)
        {
            // Start from the row the core just made: its id, node_count,
            // timestamps and quota are authoritative; only the dialog's fields
            // are overlaid.
            var payload = created.Clone();
            payload.Name = draft.Name;
            payload.Url = draft.Url;
            payload.RenamePrefix = draft.RenamePrefix;
            payload.Include = draft.Include;
            payload.Exclude = draft.Exclude;
            payload.UpdateIntervalMinutes = draft.UpdateIntervalMinutes;
            payload.Enabled = draft.Enabled;
            try
            {
                await client.UpsertSubscriptionAsync(payload);
            }
            catch (Exception error)
            {
                Log($"新建订阅的设置在 upsert 时失败 {draft.Name}：{error.GetType().Name}: {error.Message}");
                string message = error.Message;
                try
                {
                    await client.DeleteSubscriptionAsync(created.Id);
                }
                catch (Exception undo)
                {
                    Log($"回滚新建订阅失败 {created.Id}：{undo.GetType().Name}: {undo.Message}");
                    message += Loc.F("sub.status.undoNote", undo.Message);
                }
                _subscriptionsView.ShowEditorError(message);
                return;
            }
        }

        _subscriptionsView.CloseEditor();
        await RefreshAsync();
        _subscriptionsView.ShowNotice(Loc.F("sub.status.added", draft.Name), false);
        await RefreshSubscriptionAsync(created.Id);
    }

    /// <summary>
    /// `POST /subscription/refresh_due`: only sources whose interval elapsed, as
    /// computed by the same rule as the Rust `Subscription::is_due`. Successes
    /// come back in the array; failures do not — the core records them as
    /// `last_error` on the row — so the list is re-read and any due id that the
    /// array does not cover is reported from its row, comparing against the
    /// snapshot taken before the call so an old error is not blamed on this run.
    /// </summary>
    private async Task RefreshDueSubscriptionsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowNotice(Loc.T("sub.status.coreDownDue"), true);
            return;
        }

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var due = _subscriptions
            .Where(item => item.Enabled
                && item.UpdateIntervalMinutes > 0
                && (item.UpdatedAtMs is not double last || nowMs - last >= item.UpdateIntervalMinutes * 60_000L))
            .ToList();
        var before = due.ToDictionary(
            item => item.Id,
            item => (item.LastError, item.UpdatedAtMs),
            StringComparer.Ordinal);

        _subscriptionsView.ShowNotice(Loc.T("sub.status.checkingDue"), false);
        List<RefreshOutcome> outcomes;
        try
        {
            outcomes = await client.RefreshDueAsync();
        }
        catch (Exception error)
        {
            Log($"检查到期订阅失败：{error.GetType().Name}: {error.Message}");
            _subscriptionsView.ShowNotice(Loc.F("sub.status.dueFailed", error.Message), true);
            return;
        }

        await RefreshAsync();

        var lines = new List<string>();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var outcome in outcomes)
        {
            if (outcome.Subscription is not { } subscription)
            {
                continue;
            }
            covered.Add(subscription.Id);
            lines.Add(Loc.F("sub.status.rowUpdated", subscription.Name, outcome.Imported));
        }
        bool anyFailure = false;
        foreach (var id in due.Select(item => item.Id).Where(id => !covered.Contains(id)))
        {
            var row = _subscriptions.FirstOrDefault(item => item.Id == id);
            if (row is null)
            {
                continue;
            }
            before.TryGetValue(id, out var previous);
            bool failedNow = !string.IsNullOrEmpty(row.LastError)
                && (!string.Equals(previous.LastError, row.LastError, StringComparison.Ordinal)
                    || previous.UpdatedAtMs != row.UpdatedAtMs);
            if (failedNow)
            {
                anyFailure = true;
                lines.Add(Loc.F("sub.status.rowFailed", row.Name, row.LastError));
            }
            else
            {
                lines.Add(Loc.F("sub.status.rowNoResult", row.Name));
            }
        }

        if (lines.Count == 0)
        {
            _subscriptionsView.ShowNotice(Loc.T("sub.note.noneDue"), false);
            return;
        }
        _subscriptionsView.ShowNotice(string.Join("\n", lines), anyFailure);
    }

    /// <summary>
    /// 停用/启用 one subscription. The core exposes toggles for rules and rule
    /// sets but not for subscriptions, so this is a whole-row upsert with
    /// `enabled` flipped: the row came from `list_subscriptions`, so quota,
    /// node_count, last_error, prefix, regexes and interval travel untouched.
    /// A rejected write leaves the row as it was (the store is unchanged).
    /// </summary>
    private async Task ToggleSubscriptionAsync(SubscriptionItem item)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowNotice(Loc.T("sub.status.coreDownToggle"), true);
            return;
        }
        bool wanted = !item.Enabled;
        item.Enabled = wanted;
        try
        {
            await client.UpsertSubscriptionAsync(item);
        }
        catch (Exception error)
        {
            item.Enabled = !wanted;
            Log($"切换订阅状态失败 {item.Name}：{error.GetType().Name}: {error.Message}");
            _subscriptionsView.ShowNotice(Loc.F("common.switchFailed", error.Message), true);
            return;
        }
        await RefreshAsync();
        _subscriptionsView.ShowNotice(
            wanted
                ? Loc.F("sub.status.enabled", item.Name)
                : Loc.F("sub.status.disabledNamed", item.Name),
            false);
    }

    private async Task RefreshSubscriptionAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowNotice(Loc.T("sub.status.coreDownUpdate"), true);
            return;
        }
        var item = _subscriptions.FirstOrDefault(row => row.Id == id);
        if (item is null)
        {
            return;
        }
        string name = item.Name;
        item.IsBusy = true;
        try
        {
            var outcome = await client.RefreshSubscriptionAsync(id);
            await RefreshAsync();

            var parts = new List<string> { Loc.F("sub.status.newNodes", outcome.Imported) };
            if (outcome.Removed > 0)
            {
                parts.Add(Loc.F("sub.status.replaced", outcome.Removed));
            }
            if (outcome.Filtered > 0)
            {
                parts.Add(Loc.F("sub.status.filtered", outcome.Filtered));
            }
            if (outcome.Skipped is { Count: > 0 } skipped)
            {
                parts.Add(Loc.F("sub.status.unparsed", skipped.Count));
            }
            string done = Loc.F("sub.status.updated", name, string.Join("，", parts));
            if (!string.IsNullOrEmpty(outcome.Note))
            {
                done += $" · {outcome.Note}";
            }
            _subscriptionsView.ShowNotice(done, false);
            StatusText.Text = done;
        }
        catch (Exception error)
        {
            Log($"更新订阅失败 {name}：{error.GetType().Name}: {error.Message}");
            item.IsBusy = false;
            // No RefreshAsync here: it would rebuild the rows and wipe the
            // sentence we are about to show. The row keeps the core's words.
            if (_subscriptions.FirstOrDefault(row => row.Id == id) is { } live)
            {
                live.LastError = error.Message;
            }
            _subscriptionsView.ShowNotice(Loc.F("sub.status.updateFailed", name, error.Message), true);
        }
    }

    private async Task DeleteSubscriptionAsync(SubscriptionItem item)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.CloseConfirm();
            _subscriptionsView.ShowNotice(Loc.T("sub.status.coreDownDelete"), true);
            return;
        }
        try
        {
            await client.DeleteSubscriptionAsync(item.Id);
            _subscriptionsView.CloseConfirm();
            await RefreshAsync();
            _subscriptionsView.ShowNotice(Loc.F("sub.status.deleted", item.Name), false);
        }
        catch (Exception error)
        {
            _subscriptionsView.CloseConfirm();
            _subscriptionsView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
        }
    }

    // ---- profiles ----------------------------------------------------------

    private async Task CreateProfileAsync(string name)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowDialogError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        try
        {
            await client.CreateProfileAsync(name);
        }
        catch (Exception error)
        {
            Log($"新建配置失败：{error.GetType().Name}: {error.Message}");
            _profilesView.ShowDialogError(error.Message);
            return;
        }
        _profilesView.CloseDialog();
        await RefreshAsync();
        _profilesView.ShowNotice(Loc.F("profiles.status.created", name), false);
    }

    private async Task RenameProfileAsync(ProfileItem item, string name)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowDialogError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        string oldName = item.Name;
        try
        {
            await client.RenameProfileAsync(item.Id, name);
        }
        catch (Exception error)
        {
            Log($"重命名配置失败：{error.GetType().Name}: {error.Message}");
            _profilesView.ShowDialogError(error.Message);
            return;
        }
        _profilesView.CloseDialog();
        await RefreshAsync();
        _profilesView.ShowNotice(Loc.F("profiles.status.renamed", oldName, name), false);
    }

    private async Task DeleteProfileAsync(ProfileItem item)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.CloseConfirm();
            _profilesView.ShowNotice(Loc.T("profiles.status.coreDownDelete"), true);
            return;
        }
        try
        {
            await client.DeleteProfileAsync(item.Id);
            _profilesView.CloseConfirm();
            await RefreshAsync();
            _profilesView.ShowNotice(Loc.F("profiles.status.deleted", item.Name), false);
        }
        catch (Exception error)
        {
            // Deleting the active profile is refused by the core with its own
            // 400 sentence; show it, do not pre-disable the button.
            _profilesView.CloseConfirm();
            _profilesView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
        }
    }

    private async Task SwitchProfileAsync(ProfileItem item)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowNotice(Loc.T("profiles.status.coreDownSwitch"), true);
            return;
        }
        StatusText.Text = Loc.F("profiles.status.switching", item.Name);
        try
        {
            var report = await client.SwitchProfileAsync(item.Id);
            await RefreshAsync();

            var parts = new List<string> { Loc.F("profiles.status.switched", report.Active.Name) };
            if (report.Restarted)
            {
                parts.Add(Loc.T("profiles.status.kernelRestarted"));
            }
            if (report.Stopped)
            {
                parts.Add(Loc.T("profiles.status.kernelStopped"));
            }
            if (!string.IsNullOrEmpty(report.Note))
            {
                parts.Add(report.Note);
            }
            string done = string.Join(" · ", parts);
            _profilesView.ShowNotice(done, false);
            StatusText.Text = done;
        }
        catch (Exception error)
        {
            Log($"切换配置失败 {item.Name}：{error.GetType().Name}: {error.Message}");
            _profilesView.ShowNotice(Loc.F("common.switchFailed", error.Message), true);
            StatusText.Text = Loc.F("common.switchFailed", error.Message);
        }
    }

    /// <summary>
    /// The merge text is written verbatim: the core parses the YAML, and its own
    /// sentence about the bad line comes back inside the overlay so the text can
    /// be fixed where it was typed. An empty box clears the override.
    /// </summary>
    private async Task SetProfileMergeAsync(ProfileItem item, string text)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowMergeError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        try
        {
            var updated = await client.SetProfileMergeAsync(item.Id, text);
            _profilesView.CloseMerge();
            await RefreshAsync();
            _profilesView.ShowNotice(updated.HasMerge
                ? Loc.F("profiles.status.mergeSaved", item.Name, updated.MergeLineCount)
                : Loc.F("profiles.status.mergeCleared", item.Name), false);
        }
        catch (Exception error)
        {
            Log($"保存合并覆盖失败 {item.Id}：{error.GetType().Name}: {error.Message}");
            _profilesView.ShowMergeError(error.Message);
        }
    }

    // ---- routing -----------------------------------------------------------

    /// <summary>
    /// Read the group list for the routing page's group action. Deliberately
    /// separate from <see cref="RefreshAsync"/>: a failed group read must not
    /// blank the routing table, it must say "this list was not read" in the
    /// action area. The stale <see cref="_groups"/> is passed along with
    /// <c>known: false</c>, and the view is told not to trust it.
    /// </summary>
    private async Task RefreshRoutingGroupsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _routingView.SetGroups(
                false,
                [],
                _coreDownMessage ?? Loc.T("groups.error.coreDown"));
            return;
        }
        try
        {
            var groups = await client.GetGroupsAsync();
            _groups = groups;
            RebuildGroupRows();
            _routingView.SetGroups(true, groups, null);
        }
        catch (Exception error)
        {
            Log($"读策略组列表失败（路由页）：{error.GetType().Name}: {error.Message}");
            _routingView.SetGroups(false, _groups, error.Message);
        }
    }

    /// <summary>
    /// The process picker's one read. A failure shows the core's verbatim
    /// sentence inside the dialog; an empty list would claim "no processes",
    /// which is a different statement.
    /// </summary>
    private async Task PickProcessAsync()
    {
        var client = _client;
        if (client is null)
        {
            _routingView.ShowProcessError(Loc.T("routing.status.coreDownProcess"));
            return;
        }
        try
        {
            var processes = await client.ListProcessesAsync();
            _routingView.ShowProcesses(processes);
        }
        catch (Exception error)
        {
            Log($"读进程列表失败：{error.GetType().Name}: {error.Message}");
            _routingView.ShowProcessError(error.Message);
        }
    }

    /// <summary>
    /// Upsert answers the whole table. The form stays open on failure (the core
    /// names the field), and a new rule's id was minted in the view because the
    /// core keys on it and never generates one.
    /// </summary>
    private async Task SaveRuleAsync(RoutingRule rule)
    {
        var client = _client;
        if (client is null)
        {
            _routingView.ShowFormError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        _routingView.SetBusy(true);
        try
        {
            await client.UpsertRuleAsync(rule);
        }
        catch (Exception error)
        {
            Log($"保存规则失败 {rule.Name}：{error.GetType().Name}: {error.Message}");
            _routingView.SetBusy(false);
            _routingView.ShowFormError(error.Message);
            return;
        }
        _routingView.SetBusy(false);
        _routingView.CloseForm();
        await RefreshAsync();
        _routingView.ShowNotice(Loc.F("routing.status.saved", rule.Name), false);
    }

    private async Task TestDomainAsync(string domain)
    {
        var client = _client;
        if (client is null)
        {
            _routingView.ShowNotice(Loc.T("routing.status.coreDownTest"), true);
            return;
        }
        _routingView.SetBusy(true);
        try
        {
            var result = await client.TestDomainAsync(domain);
            _routingView.ShowTestResult(domain, result);
        }
        catch (Exception error)
        {
            Log($"测试域名失败 {domain}：{error.GetType().Name}: {error.Message}");
            _routingView.ShowNotice(Loc.F("routing.status.testFailed", error.Message), true);
        }
        finally
        {
            _routingView.SetBusy(false);
        }
    }

    private async Task MoveRuleAsync(string id, int delta)
    {
        var client = _client;
        if (client is null)
        {
            _routingView.ShowNotice(Loc.T("routing.status.coreDownMove"), true);
            return;
        }
        try
        {
            // The move route answers the reordered table; rendering it avoids a
            // full refresh for one swapped pair.
            ReplaceAll(_rules, await client.MoveRuleAsync(id, delta));
            _routingView.Render(true, _rules);
        }
        catch (Exception error)
        {
            Log($"调整规则顺序失败 {id}：{error.GetType().Name}: {error.Message}");
            _routingView.ShowNotice(Loc.F("routing.status.moveFailed", error.Message), true);
        }
    }

    private async Task ToggleRuleAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _routingView.ShowNotice(Loc.T("routing.status.coreDownToggle"), true);
            return;
        }
        try
        {
            ReplaceAll(_rules, await client.ToggleRuleAsync(id));
            _routingView.Render(true, _rules);
        }
        catch (Exception error)
        {
            Log($"切换规则启用状态失败 {id}：{error.GetType().Name}: {error.Message}");
            _routingView.ShowNotice(Loc.F("common.switchFailed", error.Message), true);
        }
    }

    private async Task DeleteRuleAsync(RoutingRule rule)
    {
        var client = _client;
        if (client is null)
        {
            _routingView.CloseConfirm();
            _routingView.ShowNotice(Loc.T("routing.status.coreDownDelete"), true);
            return;
        }
        try
        {
            await client.DeleteRuleAsync(rule.Id);
            _routingView.CloseConfirm();
            await RefreshAsync();
            _routingView.ShowNotice(Loc.F("routing.status.deleted", rule.Name), false);
        }
        catch (Exception error)
        {
            _routingView.CloseConfirm();
            _routingView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
        }
    }

    // ---- rule sets ---------------------------------------------------------

    private async Task CreateRuleSetAsync(string name, string url)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowCreateError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        _ruleSetsView.SetBusy(true);
        try
        {
            await client.CreateRuleSetAsync(name, url);
        }
        catch (Exception error)
        {
            Log($"新建规则集失败 {name}：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.SetBusy(false);
            _ruleSetsView.ShowCreateError(error.Message);
            return;
        }
        _ruleSetsView.SetBusy(false);
        _ruleSetsView.CloseCreate();
        await RefreshAsync();
        _ruleSetsView.ShowNotice(string.IsNullOrWhiteSpace(url)
            ? Loc.F("rs.status.localCreated", name)
            : Loc.F("rs.status.remoteCreated", name), false);
    }

    private async Task ToggleRuleSetAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowNotice(Loc.T("rs.status.coreDownToggle"), true);
            return;
        }
        try
        {
            ReplaceAll(_ruleSets, await client.ToggleRuleSetAsync(id));
            _ruleSetsView.Render(true, _ruleSets, _geoAssets);
        }
        catch (Exception error)
        {
            Log($"切换规则集启用状态失败 {id}：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.ShowNotice(Loc.F("common.switchFailed", error.Message), true);
        }
    }

    /// <summary>
    /// Network work: the core downloads the list, so this takes as long as the
    /// remote server does. The whole page is disabled meanwhile — a second click
    /// would race the first download.
    /// </summary>
    private async Task RefreshRuleSetAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowNotice(Loc.T("rs.status.coreDownUpdate"), true);
            return;
        }
        var set = _ruleSets.FirstOrDefault(item => item.Id == id);
        _ruleSetsView.SetBusy(true);
        StatusText.Text = Loc.F("rs.status.fetching", set?.Name);
        try
        {
            var updated = await client.RefreshRuleSetAsync(id);
            await RefreshAsync();
            string done = Loc.F("rs.status.updated", updated.Name, updated.EntryText, updated.UpdatedText);
            if (!string.IsNullOrEmpty(updated.LastError))
            {
                done += Loc.F("rs.status.coreNote", updated.LastError);
            }
            _ruleSetsView.ShowNotice(done, false);
            StatusText.Text = done;
        }
        catch (Exception error)
        {
            Log($"更新规则集失败 {id}：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.ShowNotice(Loc.F("common.updateFailed", error.Message), true);
            StatusText.Text = Loc.F("rs.status.updateFailed", error.Message);
        }
        finally
        {
            _ruleSetsView.SetBusy(false);
        }
    }

    private async Task SetRuleSetTextAsync(string id, string text)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowTextError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        _ruleSetsView.SetBusy(true);
        try
        {
            var updated = await client.SetRuleSetTextAsync(id, text);
            _ruleSetsView.SetBusy(false);
            _ruleSetsView.CloseText();
            await RefreshAsync();
            _ruleSetsView.ShowNotice(Loc.F("rs.status.bodySaved", updated.Name, updated.EntryCount), false);
        }
        catch (Exception error)
        {
            // An unparseable line comes back as the core's 400 sentence; the
            // overlay stays open so the text can be corrected.
            Log($"写入规则集正文失败 {id}：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.SetBusy(false);
            _ruleSetsView.ShowTextError(error.Message);
        }
    }

    /// <summary>
    /// Rename is an upsert of the same row: the core has no narrower route, so
    /// every other field is sent back unchanged. `source` follows the URL — a
    /// local set given an address becomes a remote one.
    /// </summary>
    private async Task RenameRuleSetAsync(RuleSet set, string name, string url)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowRenameError(Loc.T("common.coreDownFirstRefresh"));
            return;
        }
        string trimmed = (url ?? string.Empty).Trim();
        var payload = new RuleSet
        {
            Id = set.Id,
            Name = name,
            Enabled = set.Enabled,
            Source = trimmed.Length == 0 ? "local" : "remote",
            Url = trimmed,
            UpdateIntervalMinutes = set.UpdateIntervalMinutes,
            UpdatedAtMs = set.UpdatedAtMs,
            EntryCount = set.EntryCount,
            LastError = set.LastError,
        };
        _ruleSetsView.SetBusy(true);
        try
        {
            await client.UpsertRuleSetAsync(payload);
        }
        catch (Exception error)
        {
            Log($"改名规则集失败 {set.Id}：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.SetBusy(false);
            _ruleSetsView.ShowRenameError(error.Message);
            return;
        }
        _ruleSetsView.SetBusy(false);
        _ruleSetsView.CloseRename();
        await RefreshAsync();
        _ruleSetsView.ShowNotice(Loc.F("rs.status.renamed", set.Name, name), false);
    }

    private async Task DeleteRuleSetAsync(RuleSet set)
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.CloseConfirm();
            _ruleSetsView.ShowNotice(Loc.T("rs.status.coreDownDelete"), true);
            return;
        }
        try
        {
            await client.DeleteRuleSetAsync(set.Id);
            _ruleSetsView.CloseConfirm();
            await RefreshAsync();
            _ruleSetsView.ShowNotice(Loc.F("rs.status.deleted", set.Name), false);
        }
        catch (Exception error)
        {
            _ruleSetsView.CloseConfirm();
            _ruleSetsView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
        }
    }

    /// <summary>
    /// Downloads tens of MB from GitHub. The 5-second client would time out
    /// mid-write, so CoreClient sends this one on its slow pool; here the page
    /// stays disabled and the status bar says what is happening.
    /// </summary>
    private async Task UpdateGeoAssetsAsync()
    {
        var client = _client;
        if (client is null)
        {
            _ruleSetsView.ShowNotice(Loc.T("rs.geo.status.coreDown"), true);
            return;
        }
        if (_busy)
        {
            return;
        }
        _busy = true;
        _ruleSetsView.SetBusy(true);
        StatusText.Text = Loc.T("rs.geo.status.updating");
        try
        {
            var result = await client.UpdateGeoAssetsAsync();
            await RefreshAsync();
            _ruleSetsView.ShowNotice(result.Summary(), false);
            StatusText.Text = result.Summary();
        }
        catch (Exception error)
        {
            Log($"更新 geo 文件失败：{error.GetType().Name}: {error.Message}");
            _ruleSetsView.ShowNotice(Loc.F("common.updateFailed", error.Message), true);
            StatusText.Text = Loc.F("rs.geo.status.failed", error.Message);
        }
        finally
        {
            _busy = false;
            _ruleSetsView.SetBusy(false);
        }
    }

    private async Task ProbeNodeAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("nodes.status.coreDownTest");
            return;
        }
        if (node.IsProbing)
        {
            return;
        }

        node.IsProbing = true;
        // The badge says which probe produced the number: this button is the
        // TCP handshake, the other one is the throwaway-kernel measurement.
        node.LatencyKind = "tcp";
        try
        {
            var milliseconds = await client.TestNodeLatencyAsync(node.Id);
            node.LatencyMs = milliseconds;
            node.LatencyError = milliseconds is null ? Loc.T("nodes.status.noMs") : null;
        }
        catch (Exception error)
        {
            Log($"测速失败 {node.Name}：{error.GetType().Name}: {error.Message}");
            node.LatencyMs = null;
            node.LatencyError = error.Message;
        }
        finally
        {
            node.IsProbing = false;
        }
    }

    private async Task ProbeAllAsync()
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("nodes.status.coreDownTest");
            return;
        }
        if (_probing || _nodes.Count == 0)
        {
            return;
        }

        _probing = true;
        var snapshot = _nodes.ToList();
        foreach (var node in snapshot)
        {
            node.IsProbing = true;
            node.LatencyKind = "tcp";
        }
        StatusText.Text = Loc.F("nodes.status.testing", snapshot.Count);
        try
        {
            var rows = await client.TestNodesLatencyAsync(snapshot.Select(node => node.Id).ToList());
            var byId = rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
            foreach (var node in snapshot)
            {
                if (byId.TryGetValue(node.Id, out var row))
                {
                    node.LatencyMs = row.Ms;
                    node.LatencyError = row.Error;
                }
                else
                {
                    node.LatencyMs = null;
                    node.LatencyError = Loc.T("nodes.status.noField");
                }
            }
            StatusText.Text = Loc.F("nodes.status.testDone", rows.Count(row => row.Ms is not null), snapshot.Count);
        }
        catch (Exception error)
        {
            Log($"批量测速失败：{error.GetType().Name}: {error.Message}");
            StatusText.Text = Loc.F("nodes.status.testFailed", error.Message);
        }
        finally
        {
            foreach (var node in snapshot)
            {
                node.IsProbing = false;
            }
            _probing = false;
        }
    }

    /// <summary>
    /// Repaint the node page from the list a write returned. This is a rebuild,
    /// not a patch: upsert / delete / move all answer with the whole ordered list,
    /// and MergeNodes deliberately leaves existing rows where they are — so the
    /// only way to show the order the core just produced is to follow its array.
    /// Per-row state that belongs to us (a latency already measured, a checked
    /// box) is carried across by id.
    /// </summary>
    private void ApplyNodeList(IReadOnlyList<NodeDocument> documents)
    {
        Dictionary<string, NodeItem> previous = new(StringComparer.Ordinal);
        foreach (var node in _nodes)
        {
            previous[node.Id] = node;
        }

        var checkedIds = new HashSet<string>(
            _nodes.Where(node => node.IsSelected).Select(node => node.Id),
            StringComparer.Ordinal);

        _nodes.Clear();
        foreach (var document in documents)
        {
            var item = document.ToNodeItem();
            if (previous.TryGetValue(item.Id, out var old))
            {
                item.LatencyMs = old.LatencyMs;
                item.LatencyError = old.LatencyError;
                item.LatencyKind = old.LatencyKind;
                item.IsRunning = old.IsRunning;
            }

            item.IsSelected = checkedIds.Contains(item.Id);
            _nodes.Add(item);
        }

        _nodesView.Render(_status, _nodes);
    }

    /// <summary>
    /// GET /nodes carries five fields only (core endpoints.rs NodeView, with a test
    /// pinning that key set). Tags and the transport/security words live on
    /// POST /node/list_nodes, so a refresh reads them from there; without this the
    /// cards would lose their tag line and layer labels on every refresh. A
    /// failure here is decoration only — the list itself is already on screen.
    /// </summary>
    private async Task EnrichNodeLayersAsync(IReadOnlyList<NodeItem> nodes)
    {
        var client = _client;
        if (client is null || nodes.Count == 0)
        {
            return;
        }

        try
        {
            var documents = await client.ListNodesAsync();
            Dictionary<string, NodeDocument> byId = new(StringComparer.Ordinal);
            foreach (var document in documents)
            {
                byId[document.Id] = document;
            }

            foreach (var node in nodes)
            {
                if (!byId.TryGetValue(node.Id, out var document))
                {
                    continue;
                }

                node.TagsText = string.Join(" · ", document.Tags);
                node.TransportLabel = NodeDocument.TransportLabelOf(document.TransportKind);
                node.SecurityLabel = NodeDocument.SecurityLabelOf(document.SecurityKind);
            }

            // Stored probes: /node/node_probes is the only place a measurement
            // survives a restart (and the only trace of a Loc.T("nodes.realDelay") run). Fill a
            // row only when this session has no newer answer for it, so an
            // older record can never overwrite a fresh click.
            try
            {
                var probes = await client.GetNodeProbesAsync();
                foreach (var node in nodes)
                {
                    if (node.LatencyMs is not null || node.LatencyError is not null)
                    {
                        continue;
                    }

                    if (probes.TryGetValue(node.Id, out var probe) && probe.DelayMs is int stored)
                    {
                        node.LatencyMs = stored;
                        node.LatencyKind = probe.Kind == "real" ? "real" : "tcp";
                    }
                }
            }
            catch (Exception error)
            {
                Log($"读取测速记录失败：{error.GetType().Name}: {error.Message}");
            }
        }
        catch (Exception error)
        {
            Log($"读取节点细节失败：{error.GetType().Name}: {error.Message}");
        }
    }

    /// <summary>Re-read /status after a write so Loc.T("settings.service.runningOn") is not left stale.</summary>
    private async Task SyncNodeStatusAsync()
    {
        var client = _client;
        if (client is null)
        {
            return;
        }

        try
        {
            _status = await client.GetStatusAsync();
            _nodesView.Render(_status, _nodes);
            // 写完节点后底部那一行要回到「内核 / 系统代理」的真相：调用方先把
            // "正在保存…/正在删除…" 写进 StatusText，若只更新 _status 而不重画，
            // 就会留下一条已经过时的进行时文案（I-14，§88 真机复现）。
            ApplyStatusText();
        }
        catch (Exception error)
        {
            Note(error);
        }
    }

    private async Task SaveNodeAsync(NodeSaveRequest request)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowEditorError(Loc.T("nodes.status.coreDownSave"));
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = Loc.F("nodes.status.saving", request.Node.Name);
        try
        {
            var list = await client.UpsertNodeAsync(request.Node);
            ApplyNodeList(list);
            _nodesView.CloseEditor();
            await SyncNodeStatusAsync();
            _nodesView.ShowNotice(Loc.F("nodes.status.saved", request.Node.Name), false);
        }
        catch (Exception error)
        {
            Note(error);
            // The core's sentence goes to the form untouched: it names the field
            // that is wrong far more precisely than "保存失败" could.
            _nodesView.ShowEditorError(error.Message);
            StatusText.Text = Loc.T("nodes.status.saveFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    /// <summary>
    /// Ask the core what the text parses into; nothing is written here. The
    /// dialog paints the four counts and only then unlocks 确认导入.
    /// </summary>
    private async Task PreviewImportAsync(NodeImportPreviewRequest request)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowImportError(Loc.T("nodes.status.coreDownPreview"));
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = Loc.T("nodes.status.parsing");
        try
        {
            var preview = await client.ImportPreviewAsync(request.Text);
            _nodesView.ShowImportPreview(preview);
            StatusText.Text = preview.Nodes.Count == 0
                ? Loc.T("nodes.status.previewEmpty")
                : Loc.F("nodes.status.previewOk", preview.Nodes.Count);
        }
        catch (Exception error)
        {
            Note(error);
            // The core's sentence, untouched — it names the offending line.
            _nodesView.ShowImportError(error.Message);
            StatusText.Text = Loc.T("nodes.status.previewFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    private async Task ImportNodesAsync(NodeImportRequest request)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowImportError(Loc.T("nodes.status.coreDownImport"));
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = Loc.T("nodes.status.importing");
        try
        {
            var outcome = await client.ImportNodesAsync(request.Text);
            ApplyNodeList(outcome.Nodes);
            _nodesView.CloseImport();
            await SyncNodeStatusAsync();

            // One sentence, built from the core's own four counters. Zero parts
            // are omitted so "新增 0 个策略组" never appears as noise.
            var sentence = new StringBuilder(Loc.F("nodes.status.imported", outcome.Imported));
            if (outcome.Duplicates > 0)
            {
                sentence.Append(Loc.F("nodes.status.importSkipped", outcome.Duplicates));
            }
            if (outcome.Groups > 0 && outcome.Rules > 0)
            {
                sentence.Append(Loc.F("nodes.status.importGroupsRules", outcome.Groups, outcome.Rules));
            }
            else if (outcome.Groups > 0)
            {
                sentence.Append(Loc.F("nodes.status.importGroups", outcome.Groups));
            }
            else if (outcome.Rules > 0)
            {
                sentence.Append(Loc.F("nodes.status.importRules", outcome.Rules));
            }
            sentence.Append('。');

            _nodesView.ShowNotice(sentence.ToString(), false);
            StatusText.Text = sentence.ToString();
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowImportError(error.Message);
            StatusText.Text = Loc.T("nodes.status.importFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    private async Task DeleteNodesAsync(IReadOnlyList<string> ids)    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowNotice(Loc.T("nodes.status.coreDownDelete"), true);
            return;
        }
        if (_busy || ids.Count == 0)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = ids.Count == 1 ? Loc.T("nodes.status.deletingOne") : Loc.F("nodes.status.deletingN", ids.Count);
        try
        {
            var list = await client.DeleteNodesAsync(ids);
            ApplyNodeList(list);
            await SyncNodeStatusAsync();
            _nodesView.ShowNotice(ids.Count == 1 ? Loc.T("nodes.status.deletedOne") : Loc.F("nodes.status.deletedN", ids.Count), false);
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowNotice(Loc.F("common.deleteFailedDetail", error.Message), true);
            StatusText.Text = Loc.T("nodes.status.deleteFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    /// <summary>
    /// Exports share links for an explicit id set (single row or checked batch) and
    /// shows them in the read-only link dialog. Any core error (empty selection,
    /// unknown id, a protocol that cannot be a link) is shown verbatim in link-error.
    /// </summary>
    private async Task ExportLinksAsync(IReadOnlyList<string> ids)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowLinkError(Loc.T("nodes.status.coreDownExport"));
            return;
        }
        if (_busy || ids.Count == 0)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = ids.Count == 1 ? Loc.T("nodes.status.exportingOne") : Loc.F("nodes.status.exportingN", ids.Count);
        try
        {
            var links = await client.ExportNodeLinksAsync(ids);
            _nodesView.OpenLinkDialog(links);
            StatusText.Text = Loc.T("nodes.status.exported");
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowLinkError(error.Message);
            StatusText.Text = Loc.T("nodes.status.exportFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    private async Task ExportNodeLinkAsync(NodeItem node) => await ExportLinksAsync([node.Id]);

    /// <summary>
    /// Exports one node's link and paints it as a QR code. When the core refuses the
    /// export its sentence is shown verbatim (link-error) and no code is drawn.
    /// </summary>
    private async Task ExportNodeQrAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowQrError(Loc.T("nodes.status.coreDownExport"));
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        StatusText.Text = Loc.F("nodes.status.qrGenerating", node.Name);
        try
        {
            var links = await client.ExportNodeLinksAsync([node.Id]);
            var link = links
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
            if (string.IsNullOrEmpty(link))
            {
                _nodesView.ShowQrError(Loc.T("nodes.status.qrNoLink"));
                StatusText.Text = Loc.T("nodes.status.exportFailed");
                return;
            }

            _nodesView.OpenQrDialog(link);
            StatusText.Text = Loc.T("nodes.status.qrDone");
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowQrError(error.Message);
            StatusText.Text = Loc.T("nodes.status.exportFailed");
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    private async Task MoveNodeAsync(NodeMoveRequest request)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowNotice(Loc.T("nodes.status.coreDownMove"), true);
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        _nodesView.SetBusy(true);
        var before = _nodes.Select(item => item.Id).ToList();
        try
        {
            var list = await client.MoveNodeAsync(request.Node.Id, request.Delta);
            ApplyNodeList(list);
            var position = 0;
            for (var index = 0; index < _nodes.Count; index++)
            {
                if (_nodes[index].Id == request.Node.Id)
                {
                    position = index + 1;
                    break;
                }
            }

            var verb = request.Delta < 0 ? Loc.T("routing.moveUp") : Loc.T("routing.moveDown");
            // apply_move clamps at the ends by returning the list unchanged. Saying
            // "已上移" there would be a lie, so compare the server's order first.
            var moved = !before.SequenceEqual(_nodes.Select(item => item.Id));
            _nodesView.ShowNotice(
                position == 0
                    ? Loc.F("nodes.status.movedMissing", request.Node.Name, verb)
                    : moved
                        ? Loc.F("nodes.status.movedTo", request.Node.Name, verb, position)
                        : Loc.F("nodes.status.alreadyEdge", request.Node.Name, (request.Delta < 0 ? Loc.T("nodes.edge.first") : Loc.T("nodes.edge.last"))),
                position == 0);
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowNotice(Loc.F("nodes.status.moveFailed", error.Message), true);
        }
        finally
        {
            _busy = false;
            _nodesView.SetBusy(false);
        }
    }

    private async Task TagNodesAsync(NodeTagRequest request)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowTagError(Loc.T("nodes.status.coreDownTag"));
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            var list = await client.TagNodesAsync(request.Ids, request.Tag, request.Remove);
            ApplyNodeList(list);
            _nodesView.CloseTagDialog();
            _nodesView.ShowNotice(request.Remove
                ? Loc.F("nodes.status.tagRemoved", request.Tag)
                : Loc.F("nodes.status.tagAdded", request.Tag), false);
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowTagError(error.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task ClearNodeProbesAsync()
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowNotice(Loc.T("nodes.status.coreDownPurge"), true);
            return;
        }
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            var remaining = await client.ClearNodeProbesAsync([]);
            _nodesView.ShowNotice(
                remaining.Count == 0
                    ? Loc.T("nodes.status.purgeDone")
                    : Loc.F("nodes.status.purgeRemaining", remaining.Count),
                remaining.Count != 0);
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowNotice(Loc.F("nodes.status.purgeFailed", error.Message), true);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// 「真实延迟」: the *running* kernel measures this node
    /// (<c>POST /engine/node_delay</c>). A third measurement, not a rerun of the
    /// two neighbours: it needs the kernel up, the node must be the current one
    /// or a member of an enabled group, and only sing-box can do it. Each of
    /// those refusals is the core's own sentence, shown as is with no number —
    /// this button never turns Loc.T("nodes.probe.miss") into 0 ms.
    /// </summary>
    private async Task ProbeNodeRealAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("nodes.status.coreDownReal");
            return;
        }
        if (node.IsProbing)
        {
            return;
        }

        node.IsProbing = true;
        node.LatencyKind = "real";
        StatusText.Text = Loc.F("nodes.status.realTesting", node.Name);
        try
        {
            var milliseconds = await client.NodeDelayAsync(node.Id);
            node.LatencyMs = milliseconds;
            node.LatencyError = milliseconds is null ? Loc.T("nodes.status.noMs") : null;
            StatusText.Text = milliseconds is null
                ? Loc.F("nodes.status.realFailed", node.Name)
                : Loc.F("nodes.status.realDone", node.Name, milliseconds);
        }
        catch (Exception error)
        {
            Log($"真实延迟失败 {node.Name}：{error.GetType().Name}: {error.Message}");
            node.LatencyMs = null;
            node.LatencyError = error.Message;
            StatusText.Text = Loc.F("nodes.status.realError", error.Message);
        }
        finally
        {
            node.IsProbing = false;
        }
    }

    /// <summary>
    /// 「离线真实延迟」: the core starts a throwaway kernel and sends one request
    /// through this node (<c>POST /node/node_delay_offline</c>), so it works with
    /// the real kernel off — and can take tens of seconds, which is why the
    /// badge says 离线 and not 真实.
    /// </summary>
    private async Task ProbeNodeOfflineAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = Loc.T("nodes.status.coreDownOffline");
            return;
        }
        if (node.IsProbing)
        {
            return;
        }

        node.IsProbing = true;
        node.LatencyKind = "offline";
        StatusText.Text = Loc.F("nodes.status.offlineTesting", node.Name);
        try
        {
            var milliseconds = await client.NodeDelayOfflineAsync(node.Id);
            node.LatencyMs = milliseconds;
            node.LatencyError = milliseconds is null ? Loc.T("nodes.status.noMs") : null;
            StatusText.Text = milliseconds is null
                ? Loc.F("nodes.status.offlineFailed", node.Name)
                : Loc.F("nodes.status.offlineDone", node.Name, milliseconds);
        }
        catch (Exception error)
        {
            Log($"离线真实延迟失败 {node.Name}：{error.GetType().Name}: {error.Message}");
            node.LatencyMs = null;
            node.LatencyError = error.Message;
            StatusText.Text = Loc.F("nodes.status.offlineError", error.Message);
        }
        finally
        {
            node.IsProbing = false;
        }
    }

    // ---- home: real connectivity (P4-S5) ----------------------------------

    /// <summary>
    /// 「测延迟」on the home page: one request through the running kernel's HTTP
    /// inbound (<c>POST /engine/proxy_latency</c>). With the kernel off the core
    /// refuses before dialling; that sentence goes on the result line verbatim,
    /// so there is never a 0 ms or a leftover number.
    /// </summary>
    private async Task ProbeProxyLatencyAsync()
    {
        var client = _client;
        if (client is null)
        {
            _homeView.ShowProbeResult(Loc.T("home.probe.coreDownNoChannel"));
            return;
        }

        _homeView.SetProbeBusy(true);
        _homeView.ShowProbeResult(Loc.T("home.probe.latencyTesting"));
        StatusText.Text = Loc.T("home.probe.latencyTesting");
        try
        {
            int? milliseconds = await client.ProxyLatencyAsync();
            if (milliseconds is int value)
            {
                _homeView.ShowProbeResult(Loc.F("home.probe.latency", value));
                StatusText.Text = Loc.F("home.probe.latencyDetail", value);
            }
            else
            {
                _homeView.ShowProbeResult(Loc.T("home.probe.latencyNotNumber"));
                StatusText.Text = Loc.T("home.probe.latencyMissing");
            }
        }
        catch (CoreException error)
        {
            // 内核没在运行… / 探测超时… — the core's own words.
            _homeView.ShowProbeResult(error.Message);
            StatusText.Text = error.Message;
        }
        catch (Exception error)
        {
            Log($"测延迟失败：{error.GetType().Name}: {error.Message}");
            _homeView.ShowProbeResult(Loc.F("home.probe.latencyFailed", error.Message));
            StatusText.Text = Loc.F("home.probe.latencyFailed", error.Message);
        }
        finally
        {
            _homeView.SetProbeBusy(false);
        }

        // The probe changes what the status page can say (a dead proxy answers
        // its own way), so read /status again as the task sheet asks.
        await RefreshAsync();
    }

    /// <summary>
    /// 「测带宽」on the home page: the same inbound but a download
    /// (<c>POST /engine/proxy_speed</c>), which the core budgets in tens of
    /// seconds. Bytes/second is what comes back; the line shows Mbps because
    /// that is the unit the answer is read in (÷ 125000).
    /// </summary>
    private async Task ProbeProxySpeedAsync()
    {
        var client = _client;
        if (client is null)
        {
            _homeView.ShowProbeResult(Loc.T("home.probe.coreDownNoChannel"));
            return;
        }

        _homeView.SetProbeBusy(true);
        _homeView.ShowProbeResult(Loc.T("home.probe.speedTesting"));
        StatusText.Text = Loc.T("home.probe.speedTesting");
        try
        {
            double? bytesPerSecond = await client.ProxySpeedAsync();
            if (bytesPerSecond is double value)
            {
                double mbps = value / 125_000d;
                _homeView.ShowProbeResult(Loc.F("home.probe.speed", mbps.ToString("0.0", CultureInfo.InvariantCulture)));
                StatusText.Text = Loc.F("home.probe.speedDetail", mbps.ToString("0.0", CultureInfo.InvariantCulture));
            }
            else
            {
                _homeView.ShowProbeResult(Loc.T("home.probe.speedNotPositive"));
                StatusText.Text = Loc.T("home.probe.speedMissing");
            }
        }
        catch (CoreException error)
        {
            _homeView.ShowProbeResult(error.Message);
            StatusText.Text = error.Message;
        }
        catch (Exception error)
        {
            Log($"测速失败：{error.GetType().Name}: {error.Message}");
            _homeView.ShowProbeResult(Loc.F("nodes.status.testFailed", error.Message));
            StatusText.Text = Loc.F("nodes.status.testFailed", error.Message);
        }
        finally
        {
            _homeView.SetProbeBusy(false);
        }

        await RefreshAsync();
    }

    // ---- settings: engine discovery and preview (P4-S5) ------------------

    private readonly Dictionary<string, string> _engineVersions = new(StringComparer.OrdinalIgnoreCase);

    private bool _engineInfoBusy;

    /// <summary>
    /// What the core sees for each kernel: /engine/engine_kinds,
    /// /engine/engine_binaries, then one /engine/engine_version per binary.
    /// Versions are cached per kind+path because reading one spawns that kernel
    /// with its `version` argument; 「重新读版本」 clears the cache on purpose.
    /// A refusal (file missing, exited non-zero) is the core's sentence, verbatim.
    /// </summary>
    private async Task RefreshEngineInfoAsync(bool force = false)
    {
        var client = _client;
        if (client is null || _engineInfoBusy)
        {
            return;
        }

        _engineInfoBusy = true;
        try
        {
            IReadOnlyList<string> kinds = await client.GetEngineKindsAsync();
            IReadOnlyList<EngineBinaryInfo> binaries = await client.GetEngineBinariesAsync();
            _settingsView.SetEngineInfo(kinds, binaries);
            if (force)
            {
                _engineVersions.Clear();
            }
            foreach (EngineBinaryInfo binary in binaries)
            {
                string key = $"{binary.Kind}|{binary.Path}";
                if (_engineVersions.TryGetValue(key, out string? cached))
                {
                    _settingsView.SetEngineVersion(binary.Kind, cached);
                    _settingsView.SetKernelLocal(binary.Kind, cached);
                    continue;
                }
                try
                {
                    string version = await client.GetEngineVersionAsync(binary.Kind);
                    _engineVersions[key] = version;
                    _settingsView.SetEngineVersion(binary.Kind, version);
                    _settingsView.SetKernelLocal(binary.Kind, version);
                }
                catch (CoreException error)
                {
                    // 找不到 xray 内核文件：… / xxx 跑不起来：… — keep it whole.
                    _engineVersions[key] = error.Message;
                    _settingsView.SetEngineVersion(binary.Kind, error.Message);
                }
            }
            ApplyPreviewAvailability();
        }
        catch (CoreException error)
        {
            Log($"读内核信息失败：{error.Message}");
            _settingsView.SetEngineInfo([], []);
        }
        catch (Exception error)
        {
            Log($"读内核信息失败：{error.GetType().Name}: {error.Message}");
            _settingsView.SetEngineInfo([], []);
        }
        finally
        {
            _engineInfoBusy = false;
        }
    }

    // ---- settings: kernel update + kernel service (P4-S9) -----------------

    private bool _serviceStateBusy;
    private DateTime _serviceStateAt = DateTime.MinValue;

    /// <summary>
    /// Ask the core what upstream publishes for one kernel. Read-only: the core
    /// fetches the release metadata and stats the local binary, it never writes
    /// store.json or a file. SlowHttp, because on a dead link this waits for the
    /// core's own 30-second metadata budget.
    /// </summary>
    private async Task KernelCheckAsync(string kind)
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowKernelFailure(kind, Loc.T("settings.kernel.coreDownCheck"));
            return;
        }

        await RunBusyAsync(Loc.F("settings.kernel.upstreamChecking", kind), async () =>
        {
            _settingsView.BeginKernelCheck(kind);
            try
            {
                KernelRelease release = await client.KernelCheckAsync(kind);
                _settingsView.SetKernelRelease(release);
                StatusText.Text = Loc.F("settings.kernel.upstreamFound", kind, release.Tag, KernelFormat.ByteCount(release.Bytes));
            }
            catch (CoreException error)
            {
                _settingsView.ShowKernelFailure(kind, error.Message);
                StatusText.Text = error.Message;
            }
            catch (Exception error)
            {
                Log($"检查内核更新失败：{error.GetType().Name}: {error.Message}");
                string updateFailure = Loc.T("about.update.failed").Replace("{reason}", error.Message);
                _settingsView.ShowKernelFailure(kind, updateFailure);
                StatusText.Text = updateFailure;
            }
            finally
            {
                _settingsView.EndKernelBusy(kind);
            }
        });
    }

    /// <summary>
    /// Download and swap one kernel. The core refuses a custom binary path before
    /// touching the network; that sentence is shown verbatim and no file moves.
    /// The call can run for minutes, so the busy gate keeps other page actions
    /// from starting underneath it.
    /// </summary>
    private async Task KernelInstallAsync(string kind)
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowKernelFailure(kind, Loc.T("settings.kernel.coreDownInstall"));
            return;
        }

        await RunBusyAsync(Loc.F("settings.kernel.installingKind", kind), async () =>
        {
            _settingsView.BeginKernelInstall(kind);
            try
            {
                KernelUpdate update = await client.KernelInstallAsync(kind);
                _settingsView.SetKernelUpdate(update);
                StatusText.Text = Loc.T("settings.kernel.updated").Replace("{version}", update.Version);
                // The binary changed, so the version the engine block cached is
                // stale: re-read it so the two cards agree.
                _engineVersions.Clear();
                await RefreshEngineInfoAsync(force: true);
            }
            catch (CoreException error)
            {
                _settingsView.ShowKernelFailure(kind, error.Message);
                StatusText.Text = error.Message;
            }
            catch (Exception error)
            {
                Log($"更新内核失败：{error.GetType().Name}: {error.Message}");
                _settingsView.ShowKernelFailure(kind, Loc.F("settings.kernel.updateFailed", error.Message));
                StatusText.Text = Loc.F("settings.kernel.updateFailed", error.Message);
            }
            finally
            {
                _settingsView.EndKernelBusy(kind);
            }
        });
    }

    /// <summary>
    /// Read the service state. Read-only, cheap; throttled by the caller so it
    /// does not ask the SCM on every status tick. A failure is shown as the
    /// core's sentence, not hidden.
    /// </summary>
    private async Task RefreshServiceStateAsync()
    {
        var client = _client;
        if (client is null || _serviceStateBusy)
        {
            return;
        }

        _serviceStateBusy = true;
        _serviceStateAt = DateTime.UtcNow;
        try
        {
            ServiceState state = await client.GetServiceStateAsync();
            _settingsView.SetServiceState(state);
        }
        catch (CoreException error)
        {
            _settingsView.ShowServiceFailure(error.Message);
        }
        catch (Exception error)
        {
            Log($"读服务状态失败：{error.GetType().Name}: {error.Message}");
            _settingsView.ShowServiceFailure(Loc.F("settings.service.readFailed", error.Message));
        }
        finally
        {
            _serviceStateBusy = false;
        }
    }

    /// <summary>
    /// Install and start the kernel service. Needs an administrator token; when
    /// not elevated the core refuses with its own sentence, which is shown as is.
    /// The card is repainted from the returned state, never inferred.
    /// </summary>
    private async Task InstallKernelServiceAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowServiceFailure(Loc.T("settings.service.coreDownInstall"));
            return;
        }

        await RunBusyAsync(Loc.T("settings.service.installing"), async () =>
        {
            _settingsView.SetServiceBusy(true, Loc.T("settings.service.installing"));
            try
            {
                ServiceState state = await client.InstallServiceAsync();
                _settingsView.SetServiceState(state);
                _serviceStateAt = DateTime.UtcNow;
                StatusText.Text = state.Detail;
            }
            catch (CoreException error)
            {
                _settingsView.ShowServiceFailure(error.Message);
                StatusText.Text = error.Message;
            }
            catch (Exception error)
            {
                Log($"安装服务失败：{error.GetType().Name}: {error.Message}");
                _settingsView.ShowServiceFailure(Loc.F("settings.service.installFailed", error.Message));
                StatusText.Text = Loc.F("settings.service.installFailed", error.Message);
            }
            finally
            {
                _settingsView.SetServiceBusy(false);
            }
        });
    }

    /// <summary>Stop and remove the kernel service; repainted from the answer.</summary>
    private async Task UninstallKernelServiceAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowServiceFailure(Loc.T("settings.service.coreDownUninstall"));
            return;
        }

        await RunBusyAsync(Loc.T("settings.service.uninstalling"), async () =>
        {
            _settingsView.SetServiceBusy(true, Loc.T("settings.service.removing"));
            try
            {
                ServiceState state = await client.UninstallServiceAsync();
                _settingsView.SetServiceState(state);
                _serviceStateAt = DateTime.UtcNow;
                StatusText.Text = state.Detail;
            }
            catch (CoreException error)
            {
                _settingsView.ShowServiceFailure(error.Message);
                StatusText.Text = error.Message;
            }
            catch (Exception error)
            {
                Log($"卸载服务失败：{error.GetType().Name}: {error.Message}");
                _settingsView.ShowServiceFailure(Loc.F("settings.service.uninstallFailed", error.Message));
                StatusText.Text = Loc.F("settings.service.uninstallFailed", error.Message);
            }
            finally
            {
                _settingsView.SetServiceBusy(false);
            }
        });
    }

    /// <summary>The node a preview would render: the running one, else the selection.</summary>
    private NodeItem? PreviewNode()
    {
        if (_status is { NodeId: { Length: > 0 } runningId })
        {
            NodeItem? running = _nodes.FirstOrDefault(node => node.Id == runningId);
            if (running is not null)
            {
                return running;
            }
        }
        return _nodesView.SelectedNode ?? _nodes.FirstOrDefault();
    }

    /// <summary>
    /// Enable the settings preview button only when it can do something: the
    /// running kernel's kind (or the nodes page's choice) and one node id.
    /// </summary>
    private void ApplyPreviewAvailability()
    {
        string? kind = _status?.Running == true && !string.IsNullOrEmpty(_status.Kind)
            ? _status.Kind
            : _nodesView.EngineKind;
        _settingsView.SetPreviewAvailability(PreviewNode()?.Id, kind);
    }

    /// <summary>
    /// 「预览将要交给内核的配置」: the core renders the document in memory
    /// (<c>POST /engine/engine_config_preview</c>) and writes nothing, so this
    /// never touches configs\.
    /// </summary>
    private async Task PreviewEngineConfigAsync()
    {
        var client = _client;
        if (client is null)
        {
            _settingsView.ShowPreviewFailure(Loc.T("settings.preview.coreDownShort"));
            return;
        }

        NodeItem? node = PreviewNode();
        string? kind = _status?.Running == true && !string.IsNullOrEmpty(_status.Kind)
            ? _status.Kind
            : _nodesView.EngineKind;
        if (node is null)
        {
            _settingsView.ShowPreviewFailure(Loc.T("settings.preview.noNode"));
            return;
        }
        if (string.IsNullOrEmpty(kind))
        {
            _settingsView.ShowPreviewFailure(Loc.T("settings.preview.unknownKind"));
            return;
        }

        try
        {
            string text = await client.PreviewEngineConfigAsync(kind!, node.Id);
            _settingsView.ShowPreview(kind!, node.Name, text);
            StatusText.Text = Loc.F("settings.preview.rendered", kind, node.Name);
        }
        catch (CoreException error)
        {
            _settingsView.ShowPreviewFailure(error.Message);
            StatusText.Text = Loc.F("settings.preview.failed", error.Message);
        }
        catch (Exception error)
        {
            Log($"预览失败：{error.GetType().Name}: {error.Message}");
            _settingsView.ShowPreviewFailure(Loc.F("settings.preview.failed", error.Message));
            StatusText.Text = Loc.F("settings.preview.failed", error.Message);
        }
    }

    private async Task OpenNodeEditorAsync(string nodeId)
    {
        var client = _client;
        if (client is null)
        {
            _nodesView.ShowNotice(Loc.T("nodes.status.coreDownRead"), true);
            return;
        }

        try
        {
            var documents = await client.ListNodesAsync();
            var document = documents.FirstOrDefault(item => item.Id == nodeId);
            if (document is null)
            {
                // The row on screen is a GET /nodes row; the document may be gone.
                _nodesView.ShowNotice(Loc.T("nodes.status.gone"), true);
                await RefreshAsync();
                return;
            }

            _nodesView.OpenEditor(document);
        }
        catch (Exception error)
        {
            Note(error);
            _nodesView.ShowNotice(Loc.F("nodes.status.readFailed", error.Message), true);
        }
    }

    /// <summary>
    /// One guarded call: one status line, then re-read `/status` so the window
    /// shows what the core did, not what the click asked for.
    /// </summary>
    private async Task RunBusyAsync(string pending, Func<Task> action)
    {
        if (_busy)
        {
            return;
        }
        _busy = true;
        StatusText.Text = pending;
        try
        {
            await action();
        }
        catch (Exception error)
        {
            Log($"操作失败：{error.GetType().Name}: {error.Message}");
            _busy = false;
            // Refresh first, then speak: /status re-renders the status line, so an
            // error written before it was erased by the next tick (measured).
            await RefreshAsync();
            StatusText.Text = Loc.F("common.actionFailed", error.Message);
            return;
        }
        finally
        {
            _busy = false;
        }
        await RefreshAsync();
    }
}
