using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The connections page: one cumulative traffic sample, the live connection
/// table, and the minute history.
///
/// The core does not report a rate — `traffic_sample` returns running byte
/// totals — so the "real-time" figure here is the difference between two
/// consecutive renders divided by the wall-clock gap. When there is no previous
/// sample yet, the rate reads "—" instead of a made-up zero.
/// </summary>
public partial class TrafficPage : UserControl
{
    private readonly DispatcherTimer _timer;
    private double? _prevUp;
    private double? _prevDown;
    private DateTime _prevStamp;
    private bool _suspended;
    private bool _resumeAuto;

    public TrafficPage()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<string>? CloseRequested;

    public event EventHandler? CloseAllRequested;

    public event EventHandler? ClearHistoryRequested;

    public void Render(bool connected, TrafficSample? sample, IReadOnlyList<TrafficPoint> history)
    {
        HistoryList.ItemsSource = history;
        HistoryEmpty.IsVisible = connected && history.Count == 0;
        HistoryTitle.Text = history.Count == 0 ? "最近历史" : $"最近历史（{history.Count} 个分钟点）";

        if (!connected)
        {
            ResetRate();
            ConnectionList.ItemsSource = null;
            ConnectionList.IsVisible = false;
            ShowEmpty("core 未连接", "core 没在运行或端点已失效，读不到连接与流量。");
            SummaryText.Text = "core 未连接。";
            CloseAllButton.IsEnabled = false;
            return;
        }

        if (sample is null)
        {
            ResetRate();
            ConnectionList.ItemsSource = null;
            ConnectionList.IsVisible = false;
            ShowEmpty("内核没在运行", "启动内核后，这里才会出现连接和流量。");
            SummaryText.Text = "内核没在运行 · 累计 ↑ — · ↓ — · 速率 —";
            CloseAllButton.IsEnabled = false;
            return;
        }

        ConnectionList.ItemsSource = sample.Connections;
        bool hasRows = sample.Connections.Count > 0;
        ConnectionList.IsVisible = hasRows;

        if (!sample.SupportsConnections)
        {
            ShowEmpty("该内核不提供连接列表",
                "Xray 没有 Clash API，读不到单条连接；这里只能看累计流量。");
        }
        else if (!hasRows)
        {
            ShowEmpty("没有活动连接", "有流量经过内核时，这里会列出每条连接。");
        }
        else
        {
            EmptyState.IsVisible = false;
        }

        CloseAllButton.IsEnabled = hasRows && sample.SupportsConnections;

        var (upRate, downRate) = AdvanceRate(sample);
        string rateText = upRate is null
            ? "速率 —"
            : $"速率 ↑ {ByteText.Format(upRate)}/s · ↓ {ByteText.Format(downRate)}/s";

        SummaryText.Text = sample.SupportsConnections
            ? $"累计 ↑ {ByteText.Format(sample.UpTotal)} · ↓ {ByteText.Format(sample.DownTotal)} · {rateText} · {sample.Connections.Count} 条连接"
            : $"累计 ↑ {ByteText.Format(sample.UpTotal)} · ↓ {ByteText.Format(sample.DownTotal)} · {rateText} · 该内核不提供连接列表";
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
        if (sender is Button { DataContext: ConnectionInfo info })
        {
            CloseRequested?.Invoke(this, info.Id);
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
