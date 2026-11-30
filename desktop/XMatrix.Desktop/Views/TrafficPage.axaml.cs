using System.IO;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The connections page: one cumulative traffic sample, the live connection
/// table, and the minute history.
///
/// The core does not report a rate — `traffic_sample` returns running byte
/// totals — so the "real-time" figure here is the difference between two
/// consecutive renders divided by the wall-clock gap. When there is no previous
/// sample yet, the rate reads "—" instead of a made-up zero.
///
/// Search, the two views (one row per connection / one row per host), the four
/// orders and the CSV export are all shell-side: the kernel's table is small
/// and re-asking it for every keystroke would make the sample stutter. The
/// export writes exactly what the filter matched, UTF-8 with a BOM so Excel on
/// Windows reads Chinese hosts as Chinese instead of mojibake.
/// </summary>
public partial class TrafficPage : UserControl
{
    private readonly DispatcherTimer _timer;

    private double? _prevUp;
    private double? _prevDown;
    private DateTime _prevStamp;
    private bool _suspended;
    private bool _resumeAuto;

    private bool _connected;
    private TrafficSample? _sample;
    private IReadOnlyList<ConnectionInfo> _all = Array.Empty<ConnectionInfo>();
    private IReadOnlyList<ConnectionInfo> _filtered = Array.Empty<ConnectionInfo>();
    private IReadOnlyList<ConnectionRow> _rows = Array.Empty<ConnectionRow>();
    private ConnectionSort _sort = ConnectionSort.Start;
    private bool _grouped;
    private bool _exporting;
    private string _rateText = "速率 —";

    public TrafficPage()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);

        SortBox.SelectedIndex = 0;
        LocUi.BindContent(ModeAllButton, "conn.mode.all");
        LocUi.BindContent(ModeGroupedButton, "conn.mode.grouped");
        LocUi.BindContent(ExportButton, "conn.export");
        LocUi.BindContent(SortStartItem, "conn.sort.start");
        LocUi.BindContent(SortDownloadItem, "conn.sort.download");
        LocUi.BindContent(SortUploadItem, "conn.sort.upload");
        LocUi.BindContent(SortHostItem, "conn.sort.host");
        SearchBox.Watermark = Loc.T("conn.searchHint");
        Loc.Changed += OnLanguageChanged;
        ConnectionList.ContainerPrepared += OnContainerPrepared;

        UpdateModeButtons();
        UpdateExportEnabled();
        UpdateSummary();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<string>? CloseRequested;

    public event EventHandler? CloseAllRequested;

    public event EventHandler? ClearHistoryRequested;

    /// <summary>True when the table is rolled up by host.</summary>
    public bool IsGrouped => _grouped;

    /// <summary>The order currently applied to the visible rows.</summary>
    public ConnectionSort Sort => _sort;

    public void Render(bool connected, TrafficSample? sample, IReadOnlyList<TrafficPoint> history)
    {
        HistoryList.ItemsSource = history;
        HistoryEmpty.IsVisible = connected && history.Count == 0;
        HistoryTitle.Text = history.Count == 0 ? "最近历史" : $"最近历史（{history.Count} 个分钟点）";

        _connected = connected;
        if (!connected)
        {
            _sample = null;
            _all = Array.Empty<ConnectionInfo>();
            _filtered = Array.Empty<ConnectionInfo>();
            _rows = Array.Empty<ConnectionRow>();
            ResetRate();
            _rateText = "速率 —";
            ConnectionList.ItemsSource = null;
            ConnectionList.IsVisible = false;
            ShowEmpty("core 未连接", "core 没在运行或端点已失效，读不到连接与流量。");
            SummaryText.Text = "core 未连接。";
            CloseAllButton.IsEnabled = false;
            UpdateExportEnabled();
            return;
        }

        if (sample is null)
        {
            _sample = null;
            _all = Array.Empty<ConnectionInfo>();
            _filtered = Array.Empty<ConnectionInfo>();
            _rows = Array.Empty<ConnectionRow>();
            ResetRate();
            _rateText = "速率 —";
            ConnectionList.ItemsSource = null;
            ConnectionList.IsVisible = false;
            ShowEmpty("内核没在运行", "启动内核后，这里才会出现连接和流量。");
            SummaryText.Text = "内核没在运行 · 累计 ↑ — · ↓ — · 速率 —";
            CloseAllButton.IsEnabled = false;
            UpdateExportEnabled();
            return;
        }

        _sample = sample;
        _all = sample.Connections;
        var (upRate, downRate) = AdvanceRate(sample);
        _rateText = upRate is null
            ? "速率 —"
            : $"速率 ↑ {ByteText.Format(upRate)}/s · ↓ {ByteText.Format(downRate)}/s";
        RebuildTable();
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
        RefreshButton.IsEnabled = !busy;
        ClearHistoryButton.IsEnabled = !busy;
        ConnectionList.IsEnabled = !busy;
        if (busy)
        {
            CloseAllButton.IsEnabled = false;
        }
        UpdateExportEnabled();
    }

    /// <summary>Stop the polling timer when the page is swapped out.</summary>
    public void StopAuto()
    {
        AutoCheck.IsChecked = false;
        _timer.Stop();
    }

    /// <summary>True while the 1 s connection poll is running.</summary>
    public bool IsAuto => AutoCheck.IsChecked == true;

    /// <summary>
    /// lite_mode: stop the 1 s poll and take the switch away (unchecked +
    /// disabled, so the page cannot claim it is refreshing), remembering whether
    /// it was on.
    /// </summary>
    public void SuspendAuto()
    {
        if (_suspended)
        {
            return;
        }
        _suspended = true;
        _resumeAuto = IsAuto;
        AutoCheck.IsEnabled = false;
        AutoCheck.IsChecked = false;
        _timer.Stop();
    }

    /// <summary>lite_mode off: give the switch back and restore the remembered choice.</summary>
    public void ResumeAuto()
    {
        if (!_suspended)
        {
            return;
        }
        _suspended = false;
        AutoCheck.IsEnabled = true;
        if (_resumeAuto)
        {
            AutoCheck.IsChecked = true;
        }
    }

    /// <summary>Start polling as if the user had clicked the switch (used when lite_mode ends).</summary>
    public void StartAuto()
    {
        AutoCheck.IsEnabled = true;
        if (IsAuto)
        {
            _timer.Start();
            return;
        }
        AutoCheck.IsChecked = true;
    }

    /// <summary>
    /// Rebuild the rows from the current sample, filter, view and order. This is
    /// the only place the table is sorted or grouped, so a poll and a keystroke
    /// can never disagree about what is on screen.
    /// </summary>
    private void RebuildTable()
    {
        _filtered = ConnectionTable.Sort(
            ConnectionTable.Filter(_all, SearchBox.Text),
            _sort);
        _rows = ConnectionTable.BuildRows(_filtered, _grouped, _sort);
        ConnectionList.ItemsSource = _rows;

        bool supports = _sample?.SupportsConnections == true;
        ConnectionList.IsVisible = supports && _rows.Count > 0;

        if (!supports)
        {
            ShowEmpty("该内核不提供连接列表",
                "Xray 没有 Clash API，读不到单条连接；这里只能看累计流量。");
        }
        else if (_all.Count == 0)
        {
            ShowEmpty("没有活动连接", "有流量经过内核时，这里会列出每条连接。");
        }
        else if (_rows.Count == 0)
        {
            ShowEmpty("没有匹配的连接", "换个关键词，或清空搜索框看全部连接。");
        }
        else
        {
            EmptyState.IsVisible = false;
        }

        CloseAllButton.IsEnabled = supports && _all.Count > 0;
        UpdateExportEnabled();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        if (!_connected)
        {
            SummaryText.Text = "core 未连接。";
            return;
        }
        if (_sample is null)
        {
            SummaryText.Text = "内核没在运行 · 累计 ↑ — · ↓ — · 速率 —";
            return;
        }

        string head = $"累计 ↑ {ByteText.Format(_sample.UpTotal)} · ↓ {ByteText.Format(_sample.DownTotal)} · {_rateText}";
        if (!_sample.SupportsConnections)
        {
            SummaryText.Text = head + " · 该内核不提供连接列表";
            return;
        }

        // M is what the table is showing (connections in the list view, groups
        // in the host view); N is everything the kernel reported.
        string text = head + $" · {_rows.Count} 条连接（共 {_all.Count} 条）";
        string filter = SearchBox.Text?.Trim() ?? string.Empty;
        if (filter.Length > 0)
        {
            text += $" · 过滤「{filter}」";
        }
        if (_grouped)
        {
            text += " · 按域名聚合";
        }
        SummaryText.Text = text;
    }

    private void UpdateExportEnabled()
        => ExportButton.IsEnabled = _connected
            && _sample?.SupportsConnections == true
            && _filtered.Count > 0
            && !_exporting;

    private void UpdateModeButtons()
    {
        ModeAllButton.Classes.Set("active", !_grouped);
        ModeGroupedButton.Classes.Set("active", _grouped);
    }

    private void ShowEmpty(string title, string body)
    {
        EmptyTitle.Text = title;
        EmptyBody.Text = body;
        EmptyState.IsVisible = true;
    }

    /// <summary>
    /// Turn two successive cumulative totals into a per-second rate. The very
    /// first sample, a shrinking counter (kernel restart), or a near-zero gap
    /// all yield null rather than an invented number.
    /// </summary>
    private (double? Up, double? Down) AdvanceRate(TrafficSample sample)
    {
        var now = DateTime.UtcNow;
        double? upRate = null;
        double? downRate = null;

        if (_prevUp is { } pu && _prevDown is { } pd
            && sample.UpTotal is { } cu && sample.DownTotal is { } cd)
        {
            double seconds = (now - _prevStamp).TotalSeconds;
            if (seconds >= 0.05 && cu >= pu && cd >= pd)
            {
                upRate = (cu - pu) / seconds;
                downRate = (cd - pd) / seconds;
            }
        }

        _prevUp = sample.UpTotal;
        _prevDown = sample.DownTotal;
        _prevStamp = now;
        return (upRate, downRate);
    }

    private void ResetRate()
    {
        _prevUp = null;
        _prevDown = null;
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is not Control container
            || e.Index < 0
            || e.Index >= ConnectionList.Items.Count
            || ConnectionList.Items[e.Index] is not ConnectionRow row)
        {
            return;
        }

        // The ListBoxItem is the element UIA calls the row; give it the key-
        // derived id and a readable name so a row can be found without walking
        // the visual tree (I-12: a constant template id collapses to one row).
        AutomationProperties.SetAutomationId(container, row.AutomationId);
        AutomationProperties.SetName(container, row.AutomationName);
    }

    private void OnLanguageChanged()
    {
        SearchBox.Watermark = Loc.T("conn.searchHint");
        UpdateSummary();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        RebuildTable();
    }

    private void OnSortChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (SortBox.SelectedItem is ComboBoxItem { Tag: string tag }
            && Enum.TryParse(tag, ignoreCase: true, out ConnectionSort sort))
        {
            _sort = sort;
        }
        RebuildTable();
    }

    private void OnModeAll(object? sender, RoutedEventArgs e)
    {
        _grouped = false;
        UpdateModeButtons();
        RebuildTable();
    }

    private void OnModeGrouped(object? sender, RoutedEventArgs e)
    {
        _grouped = true;
        UpdateModeButtons();
        RebuildTable();
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (_exporting)
        {
            return;
        }

        // Export what the filter matched, not the raw kernel table. In the
        // grouped view that is the individual connections behind the roll-up
        // rows: a CSV needs real rows, not an average host.
        IReadOnlyList<ConnectionInfo> rows = _filtered;
        if (rows.Count == 0)
        {
            ShowNotice("没有可导出的连接。", true);
            return;
        }

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            ShowNotice("这个窗口拿不到文件选择器。", true);
            return;
        }

        _exporting = true;
        UpdateExportEnabled();
        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出连接 CSV",
                SuggestedFileName = $"x-matrix-connections-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                DefaultExtension = "csv",
                FileTypeChoices =
                [
                    new FilePickerFileType("CSV") { Patterns = ["*.csv"] },
                ],
                ShowOverwritePrompt = true,
            });
            if (file is null)
            {
                return;
            }

            string? path = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(path))
            {
                ShowNotice("这个文件选择器没给本地路径，导出失败。", true);
                return;
            }

            string csv = ConnectionTable.ToCsv(rows);
            // UTF-8 with BOM: without it Excel on Windows reads the file as the
            // system code page and Chinese hostnames become garbage.
            await File.WriteAllTextAsync(path, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            ShowNotice($"已导出 {rows.Count} 条连接到 {path}", false);
        }
        catch (Exception error)
        {
            ShowNotice($"导出失败：{error.Message}", true);
        }
        finally
        {
            _exporting = false;
            UpdateExportEnabled();
        }
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnAutoChanged(object? sender, RoutedEventArgs e)
    {
        if (AutoCheck.IsChecked == true)
        {
            _timer.Start();
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnCloseOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ConnectionRow row }
            && row.CloseId is { } id)
        {
            CloseRequested?.Invoke(this, id);
        }
    }

    private void OnCloseAll(object? sender, RoutedEventArgs e)
        => CloseAllRequested?.Invoke(this, EventArgs.Empty);

    private void OnClearHistory(object? sender, RoutedEventArgs e)
        => ClearHistoryRequested?.Invoke(this, EventArgs.Empty);

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }
}