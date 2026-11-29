using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The engine-log page. Two honest modes, never mixed:
///   * "刷新一次" replaces the screen with the tail of the file
///     (`engine_log_tail`, last N lines);
///   * "实时追尾" clears the screen and then appends only the bytes after a
///     byte cursor (`engine_log_delta`), restarting from 0 when the core says
///     the file got shorter.
///
/// The tail button is disabled while following, so a tail snapshot can never be
/// spliced into a delta stream and duplicate lines.
/// </summary>
public partial class LogsView : UserControl
{
    private readonly DispatcherTimer _timer;
    private double _cursor;
    private bool _userPickedKind;
    private bool _suppressKindEvent;
    private bool _suspended;
    private bool _resumeFollow;

    /// <summary>Keep the on-screen buffer bounded; logs can be arbitrarily long.</summary>
    private const int MaxChars = 600_000;
    private const int TrimTo = 400_000;

    public LogsView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => DeltaRequested?.Invoke(this, (Kind, _cursor));
        KindBox.SelectedIndex = 0;
        LinesBox.SelectedIndex = 1;
    }

    public event EventHandler<(string Kind, int Lines)>? TailRequested;

    public event EventHandler<(string Kind, double Since)>? DeltaRequested;

    public event EventHandler<string>? ClearRequested;

    public string Kind
    {
        get
        {
            if (KindBox.SelectedItem is ComboBoxItem { Tag: string tag })
            {
                return tag;
            }
            return "xray";
        }
    }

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
    /// changed the selector, follow the running engine's kind.
    /// </summary>
    public void Render(bool connected, string? engineKind)
    {
        RefreshButton.IsEnabled = connected && FollowCheck.IsChecked != true;
        ClearButton.IsEnabled = connected;
        FollowCheck.IsEnabled = connected;

        if (!connected)
        {
            _timer.Stop();
            LogText.Text = string.Empty;
            SummaryText.Text = "core 未连接，读不到内核日志。";
            return;
        }

        if (!_userPickedKind && (engineKind == "xray" || engineKind == "sing-box"))
        {
            _suppressKindEvent = true;
            KindBox.SelectedIndex = engineKind == "sing-box" ? 1 : 0;
            _suppressKindEvent = false;
        }

        UpdateSummary();
    }

    /// <summary>Replace the whole screen with a tail snapshot.</summary>
    public void SetTail(string text, int lines)
    {
        LogText.Text = Trim(text ?? string.Empty);
        MoveCaretToEnd();
        SummaryText.Text = string.IsNullOrEmpty(text)
            ? $"{KindLabel()} · 文件是空的（内核还没写过日志，或日志被清空了）"
            : $"{KindLabel()} · 已载入末尾 {lines} 行限制内的内容 · 屏上 {LogText.Text!.Length} 字符";
    }

    /// <summary>Append the bytes the core reported after the last cursor.</summary>
    public void AppendDelta(LogDelta delta)
    {
        if (delta.Reset)
        {
            LogText.Text = string.Empty;
            _cursor = 0;
        }

        if (!string.IsNullOrEmpty(delta.Text))
        {
            LogText.Text = Trim((LogText.Text ?? string.Empty) + delta.Text);
            MoveCaretToEnd();
        }

        _cursor = delta.Size ?? (_cursor + (delta.Text?.Length ?? 0));
        SummaryText.Text = $"{KindLabel()} · 实时追尾中 · 游标 {_cursor:0} 字节 · 屏上 {(LogText.Text?.Length ?? 0)} 字符"
            + (delta.Reset ? " · 文件变短，已从头重读" : string.Empty);
    }

    public void ClearLocal()
    {
        LogText.Text = string.Empty;
        _cursor = 0;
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
        RefreshButton.IsEnabled = !busy && FollowCheck.IsChecked != true;
        ClearButton.IsEnabled = !busy;
        KindBox.IsEnabled = !busy;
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
        FollowCheck.IsEnabled = true;
        if (_resumeFollow)
        {
            FollowCheck.IsChecked = true;
        }
    }

    /// <summary>Start tailing as if the user had clicked the switch (used when lite_mode ends).</summary>
    public void StartFollow()
    {
        FollowCheck.IsEnabled = true;
        if (IsFollowing)
        {
            _timer.Start();
            return;
        }
        FollowCheck.IsChecked = true;
    }

    private void UpdateSummary()
    {
        string follow = FollowCheck.IsChecked == true ? " · 实时追尾" : string.Empty;
        SummaryText.Text = $"{KindLabel()} · 行数上限 {Lines}{follow}";
    }

    private string KindLabel() => Kind == "sing-box" ? "sing-box 日志" : "Xray 日志";

    private void MoveCaretToEnd()
    {
        LogText.CaretIndex = LogText.Text?.Length ?? 0;
    }

    private static string Trim(string text)
        => text.Length <= MaxChars ? text : text[^TrimTo..];

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => TailRequested?.Invoke(this, (Kind, Lines));

    private void OnKindChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressKindEvent)
        {
            return;
        }
        _userPickedKind = true;
        RestartView();
    }

    private void OnLinesChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressKindEvent)
        {
            return;
        }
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
            RefreshButton.IsEnabled = true;
            UpdateSummary();
        }
    }

    /// <summary>Clear the screen and pull again from byte 0 for the current kind.</summary>
    private void RestartView()
    {
        LogText.Text = string.Empty;
        _cursor = 0;
        if (FollowCheck.IsChecked == true)
        {
            UpdateSummary();
            DeltaRequested?.Invoke(this, (Kind, 0));
        }
        else
        {
            TailRequested?.Invoke(this, (Kind, Lines));
        }
    }

    private void OnClear(object? sender, RoutedEventArgs e)
        => ClearRequested?.Invoke(this, Kind);

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }
}
