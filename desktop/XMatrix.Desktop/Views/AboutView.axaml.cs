using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The About page. Version / platform / arch, the update answer, the exit IP and
/// the elevation state all come from the core over its own routes; nothing here
/// is invented. The paths are the one exception: the core has no `app_paths`
/// route (§70 lists it as not routed because it needs an AppHandle), so this
/// view computes them with <see cref="Environment.GetFolderPath"/> using the
/// same layout as `src-tauri/src/lib.rs:98-112` and `src-tauri/src/service.rs:115-125`.
/// </summary>
public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        FillPaths();
        CapabilityList.ItemsSource = BuildCapabilities();
        // P4-S12: the diagnostics card is the one localised block on this page.
        // The status line is not bound: it also reports "正在打包…" and the core's
        // failure sentence, so it is re-derived from state instead of one key.
        LocUi.Bind(DiagnosticsTitle, "about.diagnostics.zip.title");
        LocUi.Bind(DiagnosticsNote, "about.diagnostics.zip.note");
        LocUi.BindContent(DiagnosticsButton, "about.diagnostics.zip.export");
        Loc.Changed += ApplyDiagnosticsState;
        ApplyDiagnosticsState();
    }

    /// <summary>Re-read every live answer (version, elevation).</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>`/system/check_update`.</summary>
    public event EventHandler? CheckUpdateRequested;

    /// <summary>`/system/exit_ip`.</summary>
    public event EventHandler? ExitIpRequested;

    /// <summary>P4-S12: 「导出诊断包…」 — the window builds and writes the zip.</summary>
    public event EventHandler? DiagnosticsRequested;

    private bool _coreConnected;
    private bool _diagnosticsBusy;

    /// <summary>
    /// B5: the button exists only when there is a core to ask. The window calls
    /// this from RenderConnected / ShowCoreDown; a core that never connected
    /// leaves the button disabled instead of offering a package with no data.
    /// </summary>
    public void SetCoreConnected(bool connected)
    {
        _coreConnected = connected;
        ApplyDiagnosticsState();
    }

    public void SetDiagnosticsBusy(bool busy)
    {
        _diagnosticsBusy = busy;
        ApplyDiagnosticsState();
    }

    /// <summary>The success sentence (with path and byte count) or the failure, verbatim.</summary>
    public void ShowDiagnosticsResult(string text, bool error)
    {
        DiagnosticsStatusText.Text = text;
        ShowNotice(text, error);
    }

    /// <summary>
    /// Ask where to save the zip. <c>null</c> means the user cancelled; a missing
    /// storage provider throws so it lands in the failure notice instead of
    /// looking like a silent cancel.
    /// </summary>
    public async Task<string?> AskSavePathAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider
            ?? throw new InvalidOperationException("这个窗口拿不到文件选择器（没有 TopLevel/StorageProvider）");
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("about.diagnostics.zip.export"),
            SuggestedFileName = $"x-matrix-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
            DefaultExtension = "zip",
            FileTypeChoices = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }],
            ShowOverwritePrompt = true,
        });
        return file?.TryGetLocalPath();
    }

    private void ApplyDiagnosticsState()
    {
        DiagnosticsButton.IsEnabled = _coreConnected && !_diagnosticsBusy;
        DiagnosticsStatusText.Text = _diagnosticsBusy
            ? Loc.T("about.diagnostics.zip.busy")
            : _coreConnected
                ? Loc.T("about.diagnostics.zip.idle")
                : Loc.T("about.diagnostics.zip.needCore");
    }

    public void RenderAppInfo(AppInfo info)
    {
        VersionText.Text = string.IsNullOrEmpty(info.Version) ? "—" : info.Version;
        PlatformText.Text = info.PlatformText;
        ArchText.Text = info.ArchText;
    }

    public void RenderElevated(bool? elevated)
    {
        ElevatedText.Text = elevated switch
        {
            true => "已提权（管理员）",
            false => "未提权（普通用户）",
            null => "问不到（core 没应答 app_elevated）",
        };
        ElevatedBadge.Classes.Set("success", elevated == true);
        ElevatedBadge.Classes.Set("danger", elevated == false);
        ElevatedBadge.Classes.Set("warning", elevated is null);
    }

    public void RenderUpdate(UpdateStatus status)
    {
        UpdateButton.Content = "检查更新";
        UpdateButton.IsEnabled = true;
        if (status.HasUpdate)
        {
            UpdateStatusText.Text = "有新版本可以装。";
            UpdateDetail.IsVisible = true;
            UpdateDetail.Text =
                $"当前 {Show(status.Current)} → 最新 {Show(status.Latest)}\n{status.Url}"
                + (string.IsNullOrWhiteSpace(status.Notes) ? string.Empty : "\n\nGitHub 上这个版本的发布说明原文（写于当时，可能已过时；能力以下面的能力表为准）：\n" + status.Notes);
        }
        else
        {
            UpdateStatusText.Text = $"已经是最新的（当前 {Show(status.Current)}，最新 {Show(status.Latest)}）。";
            UpdateDetail.IsVisible = true;
            UpdateDetail.Text = string.IsNullOrWhiteSpace(status.Notes)
                ? string.Empty
                : "GitHub 上这个版本的发布说明原文（写于当时，可能已过时；能力以下面的能力表为准）：\n" + status.Notes;
        }
    }

    /// <summary>The core's own sentence, printed as-is (it may say it could not ask).</summary>
    public void ShowUpdateError(string verbatim)
    {
        UpdateButton.Content = "检查更新";
        UpdateButton.IsEnabled = true;
        UpdateStatusText.Text = "没问到。";
        UpdateDetail.IsVisible = true;
        UpdateDetail.Text = verbatim;
    }

    public void RenderExitIp(ExitIp exit)
    {
        ExitIpButton.Content = "看出口 IP";
        ExitIpButton.IsEnabled = true;
        ExitIpStatusText.Text = $"{Show(exit.Ip)}（{exit.ViaText}）";
        ExitIpDetail.IsVisible = false;
    }

    /// <summary>
    /// No kernel and every probe failed: the core returns a sentence such as
    /// 「出口 IP 都问不到：…」. That sentence is the answer, so print it whole.
    /// </summary>
    public void ShowExitIpError(string verbatim)
    {
        ExitIpButton.Content = "看出口 IP";
        ExitIpButton.IsEnabled = true;
        ExitIpStatusText.Text = "问不到。";
        ExitIpDetail.IsVisible = true;
        ExitIpDetail.Text = verbatim;
    }

    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void SetBusy(bool busy)
    {
        UpdateButton.IsEnabled = !busy;
        ExitIpButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
    }

    private void FillPaths()
    {
        string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "com.xmatrix.client");
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(programData))
        {
            programData = @"C:\ProgramData";
        }

        DataDirText.Text = dataDir;
        EnginesDirText.Text = Path.Combine(dataDir, "engines");
        ConfigDirText.Text = Path.Combine(dataDir, "configs");
        LogDirText.Text = Path.Combine(dataDir, "logs");
        EngineLogText.Text =
            $"用户模式：{Path.Combine(dataDir, "logs", "xray.log")}"
            + $"\n服务模式：{Path.Combine(programData, "X-Matrix", "xray.log")}（服务模式把引擎日志也写进这里）";
    }

    /// <summary>
    /// The capability table, verbatim from docs/ACCEPTANCE.md §64 (product
    /// facts). Everything is 支持 — the caveats live in the note, not in a
    /// downgraded badge; §64 explicitly forbids writing 「未实现」 here.
    /// </summary>
    private static CapabilityRow[] BuildCapabilities() =>
    [
        new("系统代理", "接管 Windows 的代理设置，启动时接管、停止或退出时还原。"),
        new("分流规则", "7 种匹配方式 × 4 种动作（代理 / 直连 / 拦截 / 策略组），外加远程与本地规则集。"),
        new("策略组", "手动选择与自动测速；Xray 下组渲染成选中成员的静态副本。"),
        new("订阅", "定时刷新、读流量配额与到期日、跨订阅去重。"),
        new("连接管理", "仅 sing-box：Xray 不提供连接列表接口。"),
        new("配置备份", "导出与恢复整份配置，含本地规则集内容。"),
        new("TUN 虚拟网卡", "支持，但只对 sing-box：Xray 内核没有 TUN 入站；TUN 与系统代理互斥；非管理员要先装内核服务。"),
        new("PAC 自动配置", "可选：生成 PAC 脚本并按域名直连，只表达域名这一层（IP、端口、协议规则仍靠内核路由）。"),
        new("在线更新内核", "支持：查 GitHub Release → 下载 → 有 sha256 就核对、没有就明说「未核对」→ 替换，旧文件留 .old。"),
    ];

    private static string Show(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCheckUpdate(object? sender, RoutedEventArgs e)
    {
        UpdateButton.Content = "问 core…";
        UpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "正在问 core…";
        UpdateDetail.IsVisible = false;
        CheckUpdateRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnExitIp(object? sender, RoutedEventArgs e)
    {
        ExitIpButton.Content = "问 core…";
        ExitIpButton.IsEnabled = false;
        ExitIpStatusText.Text = "正在问 core…";
        ExitIpDetail.IsVisible = false;
        ExitIpRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnDiagnostics(object? sender, RoutedEventArgs e)
    {
        if (!_coreConnected || _diagnosticsBusy)
        {
            return;
        }

        SetDiagnosticsBusy(true);
        DiagnosticsRequested?.Invoke(this, EventArgs.Empty);
    }
}
