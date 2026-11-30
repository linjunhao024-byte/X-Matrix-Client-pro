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
        // The status line is not bound: it also reports Loc.T("about.diagnostics.zip.busy") and the core's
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
            true => Loc.T("about.elevate.admin"),
            false => Loc.T("about.elevate.user"),
            null => Loc.T("about.elevate.unknown"),
        };
        ElevatedBadge.Classes.Set("success", elevated == true);
        ElevatedBadge.Classes.Set("danger", elevated == false);
        ElevatedBadge.Classes.Set("warning", elevated is null);
    }

    public void RenderUpdate(UpdateStatus status)
    {
        UpdateButton.Content = Loc.T("about.update.check");
        UpdateButton.IsEnabled = true;
        if (status.HasUpdate)
        {
            UpdateStatusText.Text = Loc.T("about.update.available");
            UpdateDetail.IsVisible = true;
            UpdateDetail.Text =
                Loc.F("about.update.summary", Show(status.Current), Show(status.Latest), status.Url)
                + (string.IsNullOrWhiteSpace(status.Notes) ? string.Empty : Loc.T("about.update.releaseHeader") + status.Notes);
        }
        else
        {
            UpdateStatusText.Text = Loc.F("about.update.upToDate", Show(status.Current), Show(status.Latest));
            UpdateDetail.IsVisible = true;
            UpdateDetail.Text = string.IsNullOrWhiteSpace(status.Notes)
                ? string.Empty
                : Loc.T("about.update.releaseHeaderPlain") + status.Notes;
        }
    }

    /// <summary>The core's own sentence, printed as-is (it may say it could not ask).</summary>
    public void ShowUpdateError(string verbatim)
    {
        UpdateButton.Content = Loc.T("about.update.check");
        UpdateButton.IsEnabled = true;
        UpdateStatusText.Text = Loc.T("about.update.unknown");
        UpdateDetail.IsVisible = true;
        UpdateDetail.Text = verbatim;
    }

    public void RenderExitIp(ExitIp exit)
    {
        ExitIpButton.Content = Loc.T("about.exitIp.check");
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
        ExitIpButton.Content = Loc.T("about.exitIp.check");
        ExitIpButton.IsEnabled = true;
        ExitIpStatusText.Text = Loc.T("about.exitIp.unknown");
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
            Loc.F("about.logs.userMode", Path.Combine(dataDir, "logs", "xray.log"))
            + Loc.F("about.logs.serviceMode", Path.Combine(programData, "X-Matrix", "xray.log"));
    }

    /// <summary>
    /// The capability table, verbatim from docs/ACCEPTANCE.md §64 (product
    /// facts). Everything is 支持 — the caveats live in the note, not in a
    /// downgraded badge; §64 explicitly forbids writing 「未实现」 here.
    /// </summary>
    private static CapabilityRow[] BuildCapabilities() =>
    [
        new(Loc.T("about.caps.proxy"), Loc.T("about.caps.proxy.note")),
        new(Loc.T("page.routing.subtitle"), Loc.T("about.caps.rules.note")),
        new(Loc.T("ruleEditor.group"), Loc.T("about.caps.groups.note")),
        new(Loc.T("page.subscriptions.title"), Loc.T("about.caps.subscription.note")),
        new(Loc.T("about.caps.connections"), Loc.T("about.caps.connections.note")),
        new(Loc.T("about.caps.backup"), Loc.T("about.caps.backup.note")),
        new(Loc.T("about.caps.tun"), Loc.T("about.caps.tun.note")),
        new(Loc.T("about.caps.pac"), Loc.T("about.caps.pac.note")),
        new(Loc.T("about.caps.update"), Loc.T("about.caps.update.note")),
    ];

    private static string Show(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCheckUpdate(object? sender, RoutedEventArgs e)
    {
        UpdateButton.Content = Loc.T("about.update.asking");
        UpdateButton.IsEnabled = false;
        UpdateStatusText.Text = Loc.T("about.update.askingNow");
        UpdateDetail.IsVisible = false;
        CheckUpdateRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnExitIp(object? sender, RoutedEventArgs e)
    {
        ExitIpButton.Content = Loc.T("about.update.asking");
        ExitIpButton.IsEnabled = false;
        ExitIpStatusText.Text = Loc.T("about.update.askingNow");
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
