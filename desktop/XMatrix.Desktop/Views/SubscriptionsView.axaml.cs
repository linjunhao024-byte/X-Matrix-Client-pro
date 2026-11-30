using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The subscription list. It owns no data: MainWindow keeps the collection and
/// feeds it in via <see cref="Render"/>; this view only raises intents, exactly
/// like NodesView.
///
/// The create and edit dialogs are the same form: edit starts from a clone of
/// the row (so every field of the Rust struct is carried along and the upsert
/// cannot blank one), create starts from a blank row with the core's own
/// defaults.
/// </summary>
public partial class SubscriptionsView : UserControl
{
    private static string CreateHint => Loc.T("sub.importOnly.note");

    private static string EditHint => Loc.T("sub.editor.saveNote");

    private SubscriptionItem? _pendingDelete;
    private SubscriptionItem? _draft;
    private bool _editingExisting;

    public SubscriptionsView()
    {
        InitializeComponent();
    }

    public event EventHandler? RefreshRequested;

    /// <summary>`/subscription/refresh_due`; MainWindow does the calling and reporting.</summary>
    public event EventHandler? RefreshDueRequested;

    /// <summary>Raised by 保存. <c>IsNew</c> tells MainWindow to create before upserting.</summary>
    public event EventHandler<(SubscriptionItem Draft, bool IsNew)>? SaveRequested;

    public event EventHandler<SubscriptionItem>? UpdateRequested;

    /// <summary>Raised by 停用/启用. The core has no subscription toggle endpoint,
    /// so MainWindow flips `enabled` and upserts the whole row.</summary>
    public event EventHandler<SubscriptionItem>? ToggleRequested;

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
            SummaryText.Text = Loc.T("sub.error.coreDown");
            return;
        }
        int failing = items.Count(item => item.HasError);
        int disabled = items.Count(item => !item.Enabled);
        string text = Loc.F("sub.count", items.Count);
        if (disabled > 0)
        {
            text += Loc.F("sub.count.disabled", disabled);
        }
        if (failing > 0)
        {
            text += Loc.F("sub.count.failed", failing);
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

    public void ShowEditorError(string message)
    {
        EditorError.Text = message;
        EditorError.IsVisible = true;
        EditorSubmit.IsEnabled = true;
    }

    public void CloseEditor()
    {
        EditorLayer.IsVisible = false;
        EditorSubmit.IsEnabled = true;
        EditorError.IsVisible = false;
        _draft = null;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnRefreshDue(object? sender, RoutedEventArgs e)
        => RefreshDueRequested?.Invoke(this, EventArgs.Empty);

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        // 360 / enabled are the Rust `Subscription::new` defaults, so a create
        // that only fills name+url ends up identical to what the core makes.
        _draft = new SubscriptionItem { Enabled = true, UpdateIntervalMinutes = 360 };
        _editingExisting = false;
        EditorTitle.Text = Loc.T("sub.toolbar.new");
        EditorHint.Text = CreateHint;
        EditorName.Text = string.Empty;
        EditorUrl.Text = string.Empty;
        EditorRenamePrefix.Text = string.Empty;
        EditorInclude.Text = string.Empty;
        EditorExclude.Text = string.Empty;
        EditorInterval.Text = "360";
        EditorEnabled.IsChecked = true;
        OpenEditor();
        EditorName.Focus();
    }

    /// <summary>Edit starts from the row itself: an upsert replaces the whole record.</summary>
    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SubscriptionItem item })
        {
            return;
        }
        _draft = item.Clone();
        _editingExisting = true;
        EditorTitle.Text = Loc.F("sub.titleEdit", item.Name);
        EditorHint.Text = EditHint;
        EditorName.Text = item.Name;
        EditorUrl.Text = item.Url;
        EditorRenamePrefix.Text = item.RenamePrefix;
        EditorInclude.Text = item.Include;
        EditorExclude.Text = item.Exclude;
        EditorInterval.Text = item.UpdateIntervalMinutes.ToString();
        EditorEnabled.IsChecked = item.Enabled;
        OpenEditor();
        EditorName.Focus();
    }

    private void OpenEditor()
    {
        EditorError.Text = string.Empty;
        EditorError.IsVisible = false;
        EditorSubmit.IsEnabled = true;
        EditorLayer.IsVisible = true;
        SizeDialogs();
    }

    private void OnEditorCancel(object? sender, RoutedEventArgs e) => CloseEditor();

    /// <summary>
    /// Deliberately does not validate the two regexes: Rust's `regex` crate and
    /// .NET's engine disagree on syntax, so a client-side test could reject a
    /// pattern the core accepts (or accept one it rejects). The core rejects
    /// bad patterns without writing the store, and its sentence is shown as-is.
    /// </summary>
    private void OnEditorSubmit(object? sender, RoutedEventArgs e)
    {
        if (_draft is not { } draft)
        {
            CloseEditor();
            return;
        }
        string name = (EditorName.Text ?? string.Empty).Trim();
        string url = (EditorUrl.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowEditorError(Loc.T("sub.validation.nameEmpty"));
            return;
        }
        // A brand-new row is the only case where the address is typed in; an
        // edit keeps the core's URL and there is nothing to re-check here.
        if (!_editingExisting
            && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            ShowEditorError(Loc.T("sub.validation.urlScheme"));
            return;
        }
        // The Rust field is a u32, so anything a u32 accepts must be let through
        // (the model stores it as int, which is why the upper bound is checked).
        if (!long.TryParse((EditorInterval.Text ?? string.Empty).Trim(), out long interval)
            || interval < 0 || interval > uint.MaxValue)
        {
            ShowEditorError(Loc.T("sub.validation.interval"));
            return;
        }

        // The three filter strings go back exactly as typed: a rename prefix
        // like Loc.T("sub.editor.prefixPlaceholder") ends in a meaningful space, and a regex may too.
        draft.Name = name;
        draft.Url = url;
        draft.RenamePrefix = EditorRenamePrefix.Text ?? string.Empty;
        draft.Include = EditorInclude.Text ?? string.Empty;
        draft.Exclude = EditorExclude.Text ?? string.Empty;
        draft.UpdateIntervalMinutes = (int)interval;
        draft.Enabled = EditorEnabled.IsChecked == true;

        EditorError.IsVisible = false;
        EditorSubmit.IsEnabled = false;
        SaveRequested?.Invoke(this, (draft, !_editingExisting));
    }

    private void OnUpdate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SubscriptionItem item })
        {
            UpdateRequested?.Invoke(this, item);
        }
    }

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SubscriptionItem item })
        {
            ToggleRequested?.Invoke(this, item);
        }
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SubscriptionItem item })
        {
            return;
        }
        _pendingDelete = item;
        ConfirmText.Text = Loc.F("sub.confirmDelete", item.Name, item.NodeCount);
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
        if (EditorCard is null || ConfirmCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        EditorCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
    }
}