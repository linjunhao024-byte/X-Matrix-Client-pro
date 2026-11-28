using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The subscription list. It owns no data: MainWindow keeps the collection and
/// feeds it in via <see cref="Render"/>; this view only raises intents, exactly
/// like NodesView.
/// </summary>
public partial class SubscriptionsView : UserControl
{
    private SubscriptionItem? _pendingDelete;

    public SubscriptionsView()
    {
        InitializeComponent();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<(string Name, string Url)>? CreateRequested;

    public event EventHandler<SubscriptionItem>? UpdateRequested;

    public event EventHandler<SubscriptionItem>? DeleteRequested;

    public void Render(bool connected, IReadOnlyList<SubscriptionItem> items)
    {
        if (!ReferenceEquals(SubscriptionList.ItemsSource, items))
        {
            SubscriptionList.ItemsSource = items;
        }
        bool hasRows = connected && items.Count > 0;
        SubscriptionList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        if (!connected)
        {
            SummaryText.Text = "core 未连接，读不到订阅。";
            return;
        }
        int failing = items.Count(item => item.HasError);
        string text = $"{items.Count} 条订阅";
        if (failing > 0)
        {
            text += $" · {failing} 条更新失败";
        }
        SummaryText.Text = text;
    }

    /// <summary>Where the core's own sentence goes when the list itself failed.</summary>
    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void ShowDialogError(string message)
    {
        CreateError.Text = message;
        CreateError.IsVisible = true;
        CreateSubmit.IsEnabled = true;
    }

    public void CloseDialog()
    {
        CreateLayer.IsVisible = false;
        CreateSubmit.IsEnabled = true;
        CreateError.IsVisible = false;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        CreateName.Text = string.Empty;
        CreateUrl.Text = string.Empty;
        CreateError.Text = string.Empty;
        CreateError.IsVisible = false;
        CreateSubmit.IsEnabled = true;
        CreateLayer.IsVisible = true;
        SizeDialogs();
        CreateName.Focus();
    }

    private void OnCreateCancel(object? sender, RoutedEventArgs e) => CloseDialog();

    private void OnCreateSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (CreateName.Text ?? string.Empty).Trim();
        string url = (CreateUrl.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowDialogError("订阅名称不能为空。");
            return;
        }
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            ShowDialogError("订阅地址必须以 http:// 或 https:// 开头。");
            return;
        }
        CreateError.IsVisible = false;
        CreateSubmit.IsEnabled = false;
        CreateRequested?.Invoke(this, (name, url));
    }

    private void OnUpdate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SubscriptionItem item })
        {
            UpdateRequested?.Invoke(this, item);
        }
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SubscriptionItem item })
        {
            return;
        }
        _pendingDelete = item;
        ConfirmText.Text = $"删除「{item.Name}」（{item.NodeCount} 个节点）？";
        ConfirmDelete.IsEnabled = true;
        ConfirmLayer.IsVisible = true;
        SizeDialogs();
    }

    private void OnConfirmCancel(object? sender, RoutedEventArgs e) => CloseConfirm();

    private void OnConfirmDelete(object? sender, RoutedEventArgs e)
    {
        if (_pendingDelete is not { } item)
        {
            CloseConfirm();
            return;
        }
        // MainWindow closes this layer on both outcomes; disabling here only
        // stops a double click from submitting twice while the core works.
        ConfirmDelete.IsEnabled = false;
        DeleteRequested?.Invoke(this, item);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

    /// <summary>
    /// Neither overlay may be taller than the page, or a short window would cut
    /// the buttons off. The inner ScrollViewer then scrolls the form.
    /// </summary>
    private void SizeDialogs()
    {
        if (CreateCard is null || ConfirmCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        CreateCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
    }
}