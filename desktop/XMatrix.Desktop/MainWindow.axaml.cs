using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    private readonly Dictionary<string, Control> _pages = [];
    private Button[] _navButtons = [];
    private HomeView _homeView = null!;
    private NodesView _nodesView = null!;
    private SubscriptionsView _subscriptionsView = null!;
    private ProfilesView _profilesView = null!;
    private CoreClient? _client;
    private CoreStatus? _status;
    private string? _mode;
    private bool _busy;
    private bool _probing;
    private bool _dark;

    /// <summary>
    /// The pages still waiting for their slice. Title/subtitle come from the
    /// Vue router's zh strings; the note says what lands there and nothing here
    /// pretends to be a working control. Profiles and subscriptions graduated
    /// to real views in slice 2 and are built separately in BuildPages.
    /// </summary>
    private static readonly Dictionary<string, (string Title, string Subtitle, string Note)> Placeholders = new()
    {
        ["routing"] = ("路由", "分流规则", "规则编辑要等 P2 之后接入。"),
        ["groups"] = ("策略组", "把几个节点打包成一个出口", "策略组编辑要等 P2 之后接入。"),
        ["ruleSets"] = ("规则集", "远程域名与 IP 列表", "规则集管理要等 P2 之后接入。"),
        ["connections"] = ("连接", "实时连接与流量", "连接列表要等 P2 之后接入。"),
        ["logs"] = ("日志", "内核自己写下的每一行", "日志流要等 P2 之后接入。"),
        ["settings"] = ("设置", "端口、模式与系统集成", "设置编辑要等 P2 之后接入；这里现在只读地显示 core 端点。"),
        ["about"] = ("关于", "版本、目录与许可", "版本信息要等 P2 之后接入。"),
    };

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
        ShowPage("home");

        Opened += async (_, _) =>
        {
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

        _nodesView = new NodesView();
        _nodesView.RefreshRequested += async (_, _) => await RefreshAsync();
        _nodesView.TestAllRequested += async (_, _) => await ProbeAllAsync();
        _nodesView.StartRequested += async (_, node) => await StartNodeAsync(node);
        _nodesView.LatencyRequested += async (_, node) => await ProbeNodeAsync(node);

        _subscriptionsView = new SubscriptionsView();
        _subscriptionsView.RefreshRequested += async (_, _) => await RefreshAsync();
        _subscriptionsView.CreateRequested += async (_, args) => await CreateSubscriptionAsync(args.Name, args.Url);
        _subscriptionsView.UpdateRequested += async (_, item) => await RefreshSubscriptionAsync(item.Id);
        _subscriptionsView.DeleteRequested += async (_, item) => await DeleteSubscriptionAsync(item);

        _profilesView = new ProfilesView();
        _profilesView.RefreshRequested += async (_, _) => await RefreshAsync();
        _profilesView.CreateRequested += async (_, name) => await CreateProfileAsync(name);
        _profilesView.RenameRequested += async (_, args) => await RenameProfileAsync(args.Item, args.Name);
        _profilesView.DeleteRequested += async (_, item) => await DeleteProfileAsync(item);
        _profilesView.SwitchRequested += async (_, item) => await SwitchProfileAsync(item);

        _pages["home"] = _homeView;
        _pages["nodes"] = _nodesView;
        _pages["subscriptions"] = _subscriptionsView;
        _pages["profiles"] = _profilesView;

        foreach (var (page, meta) in Placeholders)
        {
            var placeholder = new PlaceholderView();
            placeholder.SetNote(meta.Note);
            _pages[page] = placeholder;
        }

        _navButtons =
        [
            NavHome, NavNodes, NavRouting, NavGroups, NavProfiles, NavRuleSets,
            NavSubscriptions, NavConnections, NavLogs, NavSettings, NavAbout,
        ];
    }

    /// <summary>
    /// The design size assumes a 1080p desktop at 100%. On a smaller or scaled
    /// screen that window would hang off the edge, taking the page buttons with
    /// it — measured at 1280×800 and 200%, where "启动内核" sat outside the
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
        if (screenWidth < 1140 || screenHeight < 760)
        {
            var dipW = Math.Max(320, Math.Floor(screenWidth / Math.Max(0.5, hostScale())));
            var dipH = Math.Max(240, Math.Floor(screenHeight / Math.Max(0.5, hostScale())));
            MinWidth = Math.Min(MinWidth, dipW);
            MinHeight = Math.Min(MinHeight, dipH);
            if (Width > dipW) { Width = dipW; }
            if (Height > dipH) { Height = dipH; }
            UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            return;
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
    private static void Log(string message)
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
        ThemeLabel.Text = dark ? "浅色模式" : "深色模式";
        if (persist)
        {
            ShellUi.Save(dark);
            if (ShellUi.LastError is { } error)
            {
                // A theme that silently resets on the next launch would look
                // like a fake switch; say so in the shell log at least.
                Log($"写主题失败：{error}");
            }
        }
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ApplyTheme(!_dark, persist: true);

    // ---- navigation -------------------------------------------------------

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

        (string title, string subtitle) = page switch
        {
            "home" => ("首页", "运行状态总览"),
            "nodes" => ("节点", "节点、策略组与延迟"),
            "subscriptions" => ("订阅", "机场链接与自动更新"),
            "profiles" => ("配置", "一套节点与规则叫一个配置"),
            _ => Placeholders.TryGetValue(page, out var meta)
                ? (meta.Title, meta.Subtitle)
                : (page, string.Empty),
        };
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;

        foreach (var button in _navButtons)
        {
            button.Classes.Set("active", button.Tag as string == page);
        }
    }

    // ---- core calls -------------------------------------------------------

    private async Task RefreshAsync()
    {
        _client?.Dispose();
        _client = null;

        var endpoint = CoreEndpoint.TryRead();
        if (endpoint is null)
        {
            ShowCoreDown("core 未运行 — 先启动 x-matrix.exe --serve，再点刷新。");
            return;
        }

        _client = new CoreClient(endpoint);
        try
        {
            var nodes = await _client.GetNodesAsync();
            MergeNodes(nodes);

            var status = await _client.GetStatusAsync();
            _status = status;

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

            RenderConnected(endpoint, status);
        }
        catch (Exception error)
        {
            // A core that is up but unresponsive is a different sentence from
            // one that never started; both are shown verbatim.
            ShowCoreDown($"连上了 {endpoint.Port} 但请求失败：{error.Message}" + (error.InnerException is null ? "" : $"（内层：{error.InnerException.Message}）"));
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

    private void RenderConnected(CoreEndpoint endpoint, CoreStatus status)
    {
        StatusPill.Classes.Set("accent", true);
        StatusPill.Classes.Set("danger", false);
        StatusPillText.Text = "core 已连接";

        StatusDot.Classes.Set("ok", status.Running);
        StatusDot.Classes.Set("error", false);
        StatusText.Text = $"内核：{status.EngineText} · 系统代理：{status.ProxyText}"
                          + (status.Running && status.MixedPort > 0 ? $" · 混合端口 {status.MixedPort}" : "");
        EndpointText.Text = $"127.0.0.1:{endpoint.Port} · pid {endpoint.Pid}";

        string? mode = status.Running && !string.IsNullOrEmpty(status.Mode) ? status.Mode : _mode;
        _homeView.Render(status, _nodes, mode, $"{CoreEndpoint.DefaultPath}（port {endpoint.Port}）");
        _nodesView.Render(status, _nodes);
        _subscriptionsView.Render(true, _subscriptions);
        _profilesView.Render(true, _profiles);
    }

    private void ShowCoreDown(string message)
    {
        _status = null;
        _mode = null;
        // Stale rows would look like live data; an empty list plus "未连接" is
        // the honest state.
        _nodes.Clear();
        _subscriptions.Clear();
        _profiles.Clear();

        StatusPill.Classes.Set("accent", false);
        StatusPill.Classes.Set("danger", true);
        StatusPillText.Text = "未连接";

        StatusDot.Classes.Set("ok", false);
        StatusDot.Classes.Set("error", true);
        StatusText.Text = message;
        EndpointText.Text = CoreEndpoint.TryRead() is { } endpoint
            ? $"127.0.0.1:{endpoint.Port} · pid {endpoint.Pid}"
            : "core.endpoint 未找到";

        _homeView.Render(null, _nodes, null, null);
        _nodesView.Render(null, _nodes);
        _subscriptionsView.Render(false, _subscriptions);
        _profilesView.Render(false, _profiles);
    }

    private async Task StartSelectedAsync()
    {
        var node = _nodesView.SelectedNode ?? _nodes.FirstOrDefault();
        if (node is null)
        {
            StatusText.Text = "没有可选节点：先给当前配置加节点。";
            return;
        }
        await StartNodeAsync(node);
    }

    private async Task StartNodeAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = "core 未连接，先点刷新。";
            return;
        }
        var kind = _nodesView.EngineKind;
        await RunBusyAsync(
            $"正在启动 {node.Name}（{(kind == "sing-box" ? "sing-box" : "Xray")}）…",
            async () => await client.StartAsync(node.Id, kind));
    }

    private async Task StopEngineAsync()
    {
        var client = _client;
        if (client is null)
        {
            return;
        }
        await RunBusyAsync("正在停止内核…", async () => await client.StopAsync());
    }

    // ---- subscriptions -----------------------------------------------------

    /// <summary>
    /// Create, then pull once immediately. The list route returns every row, so
    /// "which one is new" is the id-set difference; the pull's own failure is
    /// written onto that row because the single-source route does not persist
    /// last_error (only refresh_due does).
    /// </summary>
    private async Task CreateSubscriptionAsync(string name, string url)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowDialogError("core 未连接，先点刷新。");
            return;
        }
        var known = _subscriptions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        List<SubscriptionItem> list;
        try
        {
            list = await client.CreateSubscriptionAsync(name, url);
        }
        catch (Exception error)
        {
            Log($"新建订阅失败：{error.GetType().Name}: {error.Message}");
            _subscriptionsView.ShowDialogError(error.Message);
            return;
        }
        SubscriptionItem? created = list.FirstOrDefault(item => !known.Contains(item.Id));
        _subscriptionsView.CloseDialog();
        await RefreshAsync();
        if (created is null)
        {
            _subscriptionsView.ShowNotice("已创建，但 core 返回的列表里找不到新增项；点「更新」手动拉一次。", true);
            return;
        }
        _subscriptionsView.ShowNotice($"已添加「{name}」；正在按地址拉取…", false);
        await RefreshSubscriptionAsync(created.Id);
    }

    private async Task RefreshSubscriptionAsync(string id)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.ShowNotice("core 未连接，无法更新订阅。", true);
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

            var parts = new List<string> { $"新导入 {outcome.Imported} 个节点" };
            if (outcome.Removed > 0)
            {
                parts.Add($"替换掉 {outcome.Removed} 个旧节点");
            }
            if (outcome.Filtered > 0)
            {
                parts.Add($"按名字过滤 {outcome.Filtered} 个");
            }
            if (outcome.Skipped is { Count: > 0 } skipped)
            {
                parts.Add($"{skipped.Count} 行解析不了");
            }
            string done = $"「{name}」更新完成：{string.Join("，", parts)}";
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
            _subscriptionsView.ShowNotice($"「{name}」更新失败：{error.Message}", true);
        }
    }

    private async Task DeleteSubscriptionAsync(SubscriptionItem item)
    {
        var client = _client;
        if (client is null)
        {
            _subscriptionsView.CloseConfirm();
            _subscriptionsView.ShowNotice("core 未连接，无法删除订阅。", true);
            return;
        }
        try
        {
            await client.DeleteSubscriptionAsync(item.Id);
            _subscriptionsView.CloseConfirm();
            await RefreshAsync();
            _subscriptionsView.ShowNotice($"已删除订阅「{item.Name}」及其导入的节点。", false);
        }
        catch (Exception error)
        {
            _subscriptionsView.CloseConfirm();
            _subscriptionsView.ShowNotice($"删除失败：{error.Message}", true);
        }
    }

    // ---- profiles ----------------------------------------------------------

    private async Task CreateProfileAsync(string name)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowDialogError("core 未连接，先点刷新。");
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
        _profilesView.ShowNotice($"已新建空配置「{name}」。它还没有节点：先有节点再切换，否则内核会停。", false);
    }

    private async Task RenameProfileAsync(ProfileItem item, string name)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowDialogError("core 未连接，先点刷新。");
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
        _profilesView.ShowNotice($"已把「{oldName}」改名为「{name}」。", false);
    }

    private async Task DeleteProfileAsync(ProfileItem item)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.CloseConfirm();
            _profilesView.ShowNotice("core 未连接，无法删除配置。", true);
            return;
        }
        try
        {
            await client.DeleteProfileAsync(item.Id);
            _profilesView.CloseConfirm();
            await RefreshAsync();
            _profilesView.ShowNotice($"已删除配置「{item.Name}」。", false);
        }
        catch (Exception error)
        {
            // Deleting the active profile is refused by the core with its own
            // 400 sentence; show it, do not pre-disable the button.
            _profilesView.CloseConfirm();
            _profilesView.ShowNotice($"删除失败：{error.Message}", true);
        }
    }

    private async Task SwitchProfileAsync(ProfileItem item)
    {
        var client = _client;
        if (client is null)
        {
            _profilesView.ShowNotice("core 未连接，无法切换配置。", true);
            return;
        }
        StatusText.Text = $"正在切换到「{item.Name}」…";
        try
        {
            var report = await client.SwitchProfileAsync(item.Id);
            await RefreshAsync();

            var parts = new List<string> { $"已切换到「{report.Active.Name}」" };
            if (report.Restarted)
            {
                parts.Add("内核已按新配置重启");
            }
            if (report.Stopped)
            {
                parts.Add("内核已停止（这套配置没有可启动的节点）");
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
            _profilesView.ShowNotice($"切换失败：{error.Message}", true);
            StatusText.Text = $"切换失败：{error.Message}";
        }
    }

    private async Task ProbeNodeAsync(NodeItem node)
    {
        var client = _client;
        if (client is null)
        {
            StatusText.Text = "core 未连接，无法测速。";
            return;
        }
        if (node.IsProbing)
        {
            return;
        }

        node.IsProbing = true;
        try
        {
            var milliseconds = await client.TestNodeLatencyAsync(node.Id);
            node.LatencyMs = milliseconds;
            node.LatencyError = milliseconds is null ? "core 没有返回毫秒数" : null;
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
            StatusText.Text = "core 未连接，无法测速。";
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
        }
        StatusText.Text = $"正在测试 {snapshot.Count} 个节点…";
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
                    node.LatencyError = "core 没有返回这一项";
                }
            }
            StatusText.Text = $"测速完成：{rows.Count(row => row.Ms is not null)}/{snapshot.Count} 个节点有结果";
        }
        catch (Exception error)
        {
            Log($"批量测速失败：{error.GetType().Name}: {error.Message}");
            StatusText.Text = $"测速失败：{error.Message}";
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
            StatusText.Text = $"操作失败：{error.Message}";
            return;
        }
        finally
        {
            _busy = false;
        }
        await RefreshAsync();
    }
}
