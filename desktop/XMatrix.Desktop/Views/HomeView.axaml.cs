using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// 首页：当前节点、内核与代理状态、代理模式、快速启停。 Data comes in through
/// <see cref="Render"/>; a click leaves through an event so this view never owns
/// a CoreClient.
/// </summary>
public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    public event EventHandler? StartRequested;

    public event EventHandler? StopRequested;

    /// <summary>「测延迟」: one request through the running kernel's HTTP inbound.</summary>
    public event EventHandler? LatencyProbeRequested;

    /// <summary>「测带宽」: the same path, but a download — the slow one.</summary>
    public event EventHandler? SpeedProbeRequested;

    private bool _connected;
    private bool _running;
    private bool _probeBusy;
    private string? _probeOverride;

    /// <summary>
    /// Grey the two probe buttons while one measurement is in flight, and put
    /// them back afterwards. A speed test can run half a minute, so clicking it
    /// twice must not queue a second download.
    /// </summary>
    public void SetProbeBusy(bool busy)
    {
        _probeBusy = busy;
        ApplyProbeEnabled();
    }

    private void ApplyProbeEnabled()
    {
        bool enabled = _connected && _running && !_probeBusy;
        HomeLatencyButton.IsEnabled = enabled;
        HomeSpeedButton.IsEnabled = enabled;
    }

    /// <summary>
    /// The result line for the probe card. Passing null drops back to whatever
    /// the current connection state allows; MainWindow uses that on a new probe
    /// and then keeps its own sentence (a number, or the core's refusal verbatim)
    /// across refreshes.
    /// </summary>
    public void ShowProbeResult(string? text)
    {
        _probeOverride = text;
        HomeProbeText.Text = text ?? DefaultProbeText();
    }

    private string DefaultProbeText()
    {
        if (!_connected)
        {
            return "core 还没连上，没有可测的通道。";
        }

        // The kernel-off sentence is the core's own, not a paraphrase: the same
        // string comes back as the 500 from /engine/proxy_latency.
        return _running
            ? "内核在跑。延迟是一次往返，带宽是下载测速（可能十几秒）。"
            : "内核没在运行，测不到真实延迟；先启动内核";
    }

    public void Render(CoreStatus? status, IReadOnlyList<NodeItem> nodes, string? mode, string? endpointDisplay)
    {
        bool connected = status is not null;
        bool running = status?.Running == true;
        _connected = connected;
        _running = running;

        // A probe needs a live kernel: with it off the core refuses before it
        // dials, so the buttons are simply disabled and the line says why.
        // A number from an earlier run is dropped too: it belongs to a kernel
        // that is no longer there, and leaving it next to a disabled button
        // would read as a measurement of the current state.
        if (!running)
        {
            _probeOverride = null;
        }
        ApplyProbeEnabled();
        if (_probeOverride is null)
        {
            HomeProbeText.Text = DefaultProbeText();
        }

        NodeItem? current = null;
        if (running)
        {
            if (!string.IsNullOrEmpty(status!.NodeId))
            {
                current = nodes.FirstOrDefault(node => node.Id == status.NodeId);
            }
            current ??= string.IsNullOrEmpty(status.NodeName)
                ? null
                : nodes.FirstOrDefault(node => node.Name == status.NodeName);
        }

        // Badge: one class at a time, so the correct brush wins in both themes.
        HomeRunBadge.Classes.Set("success", running);
        HomeRunBadge.Classes.Set("danger", !connected);
        // The badge's own class styles (success/danger) paint the inner text.
        HomeRunBadgeText.Text = !connected ? "未连接" : running ? "运行中" : "已停止";

        HomeNodeName.Text = !connected
            ? "未连接"
            : running
                ? current?.Name ?? status!.NodeName ?? "运行中"
                : "未运行";
        HomeNodeMeta.Text = !connected
            ? "core 未运行：先启动 x-matrix.exe --serve"
            : running
                ? current is null
                    ? "core 报告正在运行，但在 /nodes 里找不到这个节点"
                    : $"{current.Address} · {current.ProtocolLabel}"
                : "在节点页选一个节点，然后启动内核";

        HomeEngine.Text = connected ? status!.EngineText : "未连接";
        HomeProxy.Text = connected ? status!.ProxyText : "—";
        HomeMode.Text = CoreStatus.ModeLabel(mode);
        HomeEngineState.Text = connected ? (running ? "运行中" : "未运行") : "未连接";
        HomeProxyState.Text = connected ? status!.ProxyText : "—";
        HomeModeState.Text = CoreStatus.ModeLabel(mode);
        HomeNodeCount.Text = connected ? nodes.Count.ToString() : "—";

        HomeStartButton.IsEnabled = connected && !running;
        HomeStopButton.IsEnabled = connected && running;
        HomeHint.Text = !connected
            ? "等待 core 的 core.endpoint 出现。"
            : running
                ? $"正在使用 {status!.KindLabel}；停止后可切换节点或引擎。"
                : "启动会拉起已选节点；停止会释放系统代理。";

        HomeEndpoint.Text = endpointDisplay ?? Services.CoreEndpoint.DefaultPath;
    }

    private void OnStart(object? sender, RoutedEventArgs e) => StartRequested?.Invoke(this, EventArgs.Empty);

    private void OnStop(object? sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);

    private void OnProbeLatency(object? sender, RoutedEventArgs e) => LatencyProbeRequested?.Invoke(this, EventArgs.Empty);

    private void OnProbeSpeed(object? sender, RoutedEventArgs e) => SpeedProbeRequested?.Invoke(this, EventArgs.Empty);
}
