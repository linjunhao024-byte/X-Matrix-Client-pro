using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// 节点页：内核切换、刷新、搜索、节点卡片（名称 / 协议 / 地址 / 延迟 / 测速 /
/// 启动）。 The node objects are owned by MainWindow and shared by reference, so a
/// latency probe that mutates one item repaints its card without a list rebuild.
/// </summary>
public partial class NodesView : UserControl
{
    private readonly ObservableCollection<NodeItem> _visible = [];
    private IReadOnlyList<NodeItem> _source = [];
    private string _baseSummary = string.Empty;

    public NodesView()
    {
        InitializeComponent();
        NodeList.ItemsSource = _visible;
        SearchBox.TextChanged += (_, _) => ApplyFilter();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler? TestAllRequested;

    public event EventHandler<NodeItem>? StartRequested;

    public event EventHandler<NodeItem>? LatencyRequested;

    /// <summary>The kernel the next start will use. Switching only affects start.</summary>
    public string EngineKind { get; private set; } = "xray";

    public NodeItem? SelectedNode => NodeList.SelectedItem as NodeItem;

    public void Render(CoreStatus? status, IReadOnlyList<NodeItem> nodes)
    {
        _source = nodes;
        bool running = status?.Running == true;
        string? statusKey = !string.IsNullOrEmpty(status?.NodeId) ? status!.NodeId : null;
        string? statusName = status?.NodeName;

        foreach (var node in nodes)
        {
            node.IsRunning = running
                             && (statusKey is not null
                                 ? node.Id == statusKey
                                 : !string.IsNullOrEmpty(statusName) && node.Name == statusName);
        }

        // The engine only matters at start time, so it is locked while one runs.
        SegXray.IsEnabled = !running;
        SegSingBox.IsEnabled = !running;

        ApplyFilter();

        _baseSummary = status is null
            ? "core 未连接"
            : running
                ? $"{nodes.Count} 个节点 · 正在运行 {status.KindLabel}"
                    + (string.IsNullOrEmpty(status.NodeName) ? "" : $" · {status.NodeName}")
                : $"{nodes.Count} 个节点";
        RefreshSummary();
    }

    private void ApplyFilter()
    {
        string selectedId = SelectedNode?.Id ?? string.Empty;
        string query = SearchBox.Text?.Trim() ?? string.Empty;

        _visible.Clear();
        foreach (var node in _source)
        {
            if (Matches(node, query))
            {
                _visible.Add(node);
            }
        }

        if (selectedId.Length > 0)
        {
            var restored = _visible.FirstOrDefault(node => node.Id == selectedId);
            if (restored is not null)
            {
                NodeList.SelectedItem = restored;
            }
        }

        EmptyState.IsVisible = _visible.Count == 0;
        RefreshSummary();
    }

    private static bool Matches(NodeItem node, string query)
    {
        if (query.Length == 0)
        {
            return true;
        }
        return node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
               || node.Address.Contains(query, StringComparison.OrdinalIgnoreCase)
               || node.ProtocolLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
               || node.Protocol.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshSummary()
    {
        string name = SelectedNode?.Name ?? string.Empty;
        SummaryText.Text = _baseSummary + (name.Length == 0 ? "" : $" · 已选 {name}");
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e) => RefreshSummary();

    private void OnEngineKind(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind })
        {
            EngineKind = kind;
            SegXray.Classes.Set("active", kind == "xray");
            SegSingBox.Classes.Set("active", kind == "sing-box");
        }
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnTestAll(object? sender, RoutedEventArgs e)
        => TestAllRequested?.Invoke(this, EventArgs.Empty);

    private void OnStartOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            StartRequested?.Invoke(this, node);
        }
    }

    private void OnTestOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            LatencyRequested?.Invoke(this, node);
        }
    }
}
