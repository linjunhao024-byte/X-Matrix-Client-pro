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

    public void Render(CoreStatus? status, IReadOnlyList<NodeItem> nodes, string? mode, string? endpointDisplay)
    {
        bool connected = status is not null;
        bool running = status?.Running == true;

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
}
