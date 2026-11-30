using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The engine-log page. Two honest modes, never mixed:
///   * Loc.T("logs.refreshOnce") replaces the screen with the tail of the file
///     (`engine_log_tail`, last N lines);
///   * Loc.T("logs.followLive") clears the screen and then appends only the bytes after a
///     byte cursor (`engine_log_delta`), restarting when the core says the file
///     got shorter.
///
/// On top of that this slice adds the shell-side parts:
///   * two source tabs (`logs-kind-xray`, `logs-kind-singbox`) that reload the
///     file with cursor zero when switched;
///   * a filter box that narrows what is already in memory — typing never
///     spends a request;
///   * copy, which joins exactly the visible lines (filtered or not) and says
///     Loc.T("logs.copied") for two seconds;
///   * a 3000-line cap, because a kernel left running for a day can write
///     hundreds of megabytes and the page only ever needs the recent part.
///
/// The page keeps lines as <see cref="LogLineRow"/> objects rather than one big
/// string: that is the only way each visible line can carry a
/// `logs-line-<n>` automation id (the old TextBox exposed a single blob).
/// </summary>
public partial class LogsView : UserControl
{
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _copyTimer;
    private readonly LogBuffer _buffer = new();

    private IReadOnlyList<string> _visible = Array.Empty<string>();
    private string _kind = "xray";
    private double _cursor;
    private bool _connected;
    private bool _userPickedKind;
    private bool _suspended;
    private bool _resumeFollow;
    private bool _copyShowing;
    private bool _lastDeltaReset;

    public LogsView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => DeltaRequested?.Invoke(this, (Kind, _cursor));
        _copyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _copyTimer.Tick += (_, _) => RestoreCopyLabel();

        LinesBox.SelectedIndex = 1;
        LocUi.BindContent(KindXrayButton, "logs.tab.xray");
        LocUi.BindContent(KindSingboxButton, "logs.tab.singbox");
        CopyButton.Content = Loc.T("logs.copy");
        FilterBox.Watermark = Loc.T("logs.filter");
        Loc.Changed += OnLanguageChanged;

        UpdateKindButtons();
        UpdateTable();
    }

    public event EventHandler<(string Kind, int Lines)>? TailRequested;

    public event EventHandler<(string Kind, double Since)>? DeltaRequested;

    public event EventHandler<string>? ClearRequested;

    /// <summary>Currently selected source tab; the wire name the core expects.</summary>
    public string Kind => _kind;

    public int Lines
    {
        get
        {
            if (LinesBox.SelectedItem is ComboBoxItem { Tag: string tag }
                && int.TryParse(tag, out int lines))
            {
                return lines;
            }
            return 200;
        }
    }

    /// <summary>
    /// Tell the page whether the core is reachable and, when the user has not
    /// switched tabs themselves, follow the running engine's kind.
    /// </summary>
    public void Render(bool connected, string? engineKind)
    {
        _connected = connected;
        RefreshButton.IsEnabled = connected && FollowCheck.IsChecked != true;
        ClearButton.IsEnabled = connected;
        FollowCheck.IsEnabled = connected;
        FilterBox.IsEnabled = connected;
        KindXrayButton.IsEnabled = connected;
        KindSingboxButton.IsEnabled = connected;

        if (!connected)
        {
            _timer.Stop();
            _buffer.Reset();
            _visible = Array.Empty<string>();
            LogList.ItemsSource = null;
            LogEmpty.IsVisible = true;
            LogEmpty.Text = Loc.T("logs.error.coreDown");
            SummaryText.Text = Loc.T("logs.error.coreDown");
            UpdateCopyEnabled();
            return;
        }

        if (!_userPickedKind
            && (engineKind == "xray" || engineKind == "sing-box")
            && !string.Equals(_kind, engineKind, StringComparison.Ordinal))
        {
            // The running kernel changed (or the page just connected): show the
            // file that is actually being written. Reloading is part of
            // switching sources, so the screen never mixes the two files.
            SetKind(engineKind, reload: true);
            return;
        }

        UpdateSummary();
        UpdateCopyEnabled();
    }

    /// <summary>Replace the whole screen with a tail snapshot.</summary>
    public void SetTail(string text, int lines)
    {
        _buffer.Load(text);
        _lastDeltaReset = false;
        RefreshButton.IsEnabled = _connected && FollowCheck.IsChecked != true;
        UpdateTable();
        if (FollowCheck.IsChecked != true)
        {
            // An explicit refresh is a request to look at the newest part; the
            // filter does not change that.
            ScrollToEnd();
        }
    }

    /// <summary>Append the bytes the core reported after the last cursor.</summary>
    public void AppendDelta(LogDelta delta)
    {
        if (delta.Reset)
        {
            _buffer.Reset();
            _cursor = 0;
        }

        if (!string.IsNullOrEmpty(delta.Text))
        {
            _buffer.Append(delta.Text);
        }

        _cursor = delta.Size ?? (_cursor + Encoding.UTF8.GetByteCount(delta.Text ?? string.Empty));
        _lastDeltaReset = delta.Reset;
        UpdateTable();
        if (IsFollowing)
        {
            ScrollToEnd();
        }
    }

    public void ClearLocal()
    {
        _buffer.Reset();
        _cursor = 0;
        _lastDeltaReset = false;
        UpdateTable();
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
        RefreshButton.IsEnabled = !busy && _connected && FollowCheck.IsChecked != true;
        ClearButton.IsEnabled = !busy && _connected;
        KindXrayButton.IsEnabled = !busy && _connected;
        KindSingboxButton.IsEnabled = !busy && _connected;
        FilterBox.IsEnabled = !busy && _connected;
        LinesBox.IsEnabled = !busy;
    }

    public void StopFollow()
    {
        FollowCheck.IsChecked = false;
        _timer.Stop();
    }

    /// <summary>True while the 1 s tail timer is following the log file.</summary>
    public bool IsFollowing => FollowCheck.IsChecked == true;

    /// <summary>
    /// lite_mode: stop tailing and take the switch away (unchecked + disabled, so
    /// the page cannot claim it is tailing), remembering whether it was on.
    /// </summary>
    public void SuspendFollow()
    {
        if (_suspended)
        {
            return;
        }
        _suspended = true;
        _resumeFollow = IsFollowing;
        FollowCheck.IsEnabled = false;
        FollowCheck.IsChecked = false;
        _timer.Stop();
    }

    /// <summary>lite_mode off: give the switch back and restore the remembered choice.</summary>
    public void ResumeFollow()
    {
        if (!_suspended)
        {
            return;
        }
        _suspended = false;
        FollowCheck.IsEnabled = _connected;
        if (_resumeFollow)
        {
            FollowCheck.IsChecked = true;
        }
    }

    /// <summary>Start tailing as if the user had clicked the switch (used when lite_mode ends).</summary>
    public void StartFollow()
    {
        FollowCheck.IsEnabled = _connected;
        if (IsFollowing)
        {
            _timer.Start();
            return;
        }
        FollowCheck.IsChecked = true;
    }

    private void UpdateTable()
    {
        // Filtering must not throw the reader to the top. There is no portable
        // "first visible line" API, so the pixel offset is carried over and
        // clamped to the new extent; while following, the bottom wins anyway.
        double keepOffset = IsFollowing ? 0 : LogScroller?.Offset.Y ?? 0;

        _visible = _buffer.Filter(FilterBox.Text);
        var rows = new List<LogLineRow>(_visible.Count);
        for (int index = 0; index < _visible.Count; index++)
        {
            rows.Add(new LogLineRow(index + 1, _visible[index]));
        }

        LogList.ItemsSource = rows;
        LogEmpty.IsVisible = rows.Count == 0;
        if (rows.Count == 0)
        {
            LogEmpty.Text = _buffer.Total == 0
                ? Loc.T("logs.emptyFile")
                : Loc.T("logs.noMatch");
        }

        if (!IsFollowing && keepOffset > 0)
        {
            Dispatcher.UIThread.Post(() => RestoreOffset(keepOffset), DispatcherPriority.Loaded);
        }

        UpdateCopyEnabled();
        UpdateSummary();
    }

    /// <summary>The ListBox's own scroll viewer, once it has been realized.</summary>
    private ScrollViewer? LogScroller
        => LogList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    private void RestoreOffset(double offset)
    {
        ScrollViewer? scroller = LogScroller;
        if (scroller is null)
        {
            return;
        }
        double max = Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height);
        scroller.Offset = new Vector(scroller.Offset.X, Math.Min(offset, max));
    }

    private void UpdateSummary()
    {
        if (!_connected)
        {
            SummaryText.Text = Loc.T("logs.error.coreDown");
            return;
        }

        var parts = new List<string>
        {
            KindLabel(),
            Loc.T("logs.count").Replace("{shown}", _visible.Count.ToString(CultureInfo.InvariantCulture)).Replace("{total}", _buffer.Total.ToString(CultureInfo.InvariantCulture)),
        };
        if (_buffer.Truncated)
        {
            parts.Add(Loc.F("logs.keepTail", LogBuffer.MaxLines));
        }
        if (LastFilter.Length > 0)
        {
            parts.Add(Loc.F("logs.filtered", LastFilter));
        }
        if (IsFollowing)
        {
            parts.Add(Loc.T("logs.followLive"));
        }
        if (_lastDeltaReset)
        {
            parts.Add(Loc.T("logs.truncated"));
        }
        SummaryText.Text = string.Join(" · ", parts);
    }

    private string LastFilter => FilterBox.Text?.Trim() ?? string.Empty;

    private string KindLabel() => _kind == "sing-box" ? Loc.T("logs.tab.singbox") : Loc.T("logs.tab.xray");

    private void UpdateKindButtons()
    {
        KindXrayButton.Classes.Set("active", _kind == "xray");
        KindSingboxButton.Classes.Set("active", _kind == "sing-box");
    }

    private void UpdateCopyEnabled()
        => CopyButton.IsEnabled = _connected && _visible.Count > 0;

    private void ScrollToEnd()
    {
        if (LogList.Items.Count == 0)
        {
            return;
        }
        int last = LogList.Items.Count - 1;
        Dispatcher.UIThread.Post(
            () => LogList.ScrollIntoView(last),
            DispatcherPriority.Loaded);
    }

    private void SetKind(string kind, bool reload)
    {
        string normalized = kind == "sing-box" ? "sing-box" : "xray";
        bool changed = !string.Equals(_kind, normalized, StringComparison.Ordinal);
        _kind = normalized;
        UpdateKindButtons();
        // A notice belongs to the tab that produced it ("已清空 xray 日志。");
        // carrying it across a switch reads as if it had just happened on the
        // new tab (I-16, §97).
        NoticeBar.IsVisible = false;
        if (!changed || !reload)
        {
            UpdateSummary();
            return;
        }

        _buffer.Reset();
        _cursor = 0;
        _lastDeltaReset = false;
        UpdateTable();
        if (FollowCheck.IsChecked == true)
        {
            DeltaRequested?.Invoke(this, (Kind, 0));
        }
        else
        {
            TailRequested?.Invoke(this, (Kind, Lines));
        }
    }

    /// <summary>Clear the screen and pull again from byte 0 for the current kind.</summary>
    private void RestartView()
    {
        _buffer.Reset();
        _cursor = 0;
        _lastDeltaReset = false;
        UpdateTable();
        if (FollowCheck.IsChecked == true)
        {
            DeltaRequested?.Invoke(this, (Kind, 0));
        }
        else
        {
            TailRequested?.Invoke(this, (Kind, Lines));
        }
    }

    private void RestoreCopyLabel()
    {
        _copyTimer.Stop();
        _copyShowing = false;
        CopyButton.Content = Loc.T("logs.copy");
    }

    private void OnLanguageChanged()
    {
        FilterBox.Watermark = Loc.T("logs.filter");
        if (!_copyShowing)
        {
            CopyButton.Content = Loc.T("logs.copy");
        }
        UpdateSummary();
    }

    private void OnKindXray(object? sender, RoutedEventArgs e)
    {
        _userPickedKind = true;
        SetKind("xray", reload: true);
    }

    private void OnKindSingbox(object? sender, RoutedEventArgs e)
    {
        _userPickedKind = true;
        SetKind("sing-box", reload: true);
    }

    private void OnFilterChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateTable();
        if (IsFollowing)
        {
            ScrollToEnd();
        }
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => TailRequested?.Invoke(this, (Kind, Lines));

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (_visible.Count == 0)
        {
            ShowNotice(Loc.T("logs.copyEmpty"), true);
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            ShowNotice(Loc.T("common.error.noClipboard"), true);
            return;
        }

        try
        {
            await clipboard.SetTextAsync(LogBuffer.JoinForCopy(_visible));
            _copyShowing = true;
            CopyButton.Content = Loc.T("logs.copied");
            _copyTimer.Stop();
            _copyTimer.Start();
            ShowNotice(Loc.T("logs.copied"), false);
        }
        catch (Exception error)
        {
            ShowNotice(Loc.F("logs.copyFailed", error.Message), true);
        }
    }

    private void OnLinesChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (FollowCheck.IsChecked == true)
        {
            RestartView();
        }
        else if (RefreshButton.IsEnabled)
        {
            UpdateSummary();
            TailRequested?.Invoke(this, (Kind, Lines));
        }
    }

    private void OnFollowChanged(object? sender, RoutedEventArgs e)
    {
        if (FollowCheck.IsChecked == true)
        {
            RefreshButton.IsEnabled = false;
            _timer.Start();
            RestartView();
        }
        else
        {
            _timer.Stop();
            RefreshButton.IsEnabled = _connected;
            UpdateSummary();
        }
    }

    private void OnClear(object? sender, RoutedEventArgs e)
        => ClearRequested?.Invoke(this, Kind);

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
        _copyTimer.Stop();
    }
}