using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// Profile list. Same division of labour as SubscriptionsView: the window owns
/// the data and the channel calls, the view raises intents and shows the core's
/// sentences verbatim.
/// </summary>
public partial class ProfilesView : UserControl
{
    private ProfileItem? _renaming;
    private ProfileItem? _pendingDelete;
    private ProfileItem? _mergeTarget;

    public ProfilesView()
    {
        InitializeComponent();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<string>? CreateRequested;

    public event EventHandler<(ProfileItem Item, string Name)>? RenameRequested;

    public event EventHandler<ProfileItem>? DeleteRequested;

    public event EventHandler<ProfileItem>? SwitchRequested;

    /// <summary>The core echoes <c>merge</c> back, so this is an edit round-trip.</summary>
    public event EventHandler<(ProfileItem Item, string Text)>? MergeRequested;

    public void Render(bool connected, IReadOnlyList<ProfileItem> items)
    {
        if (!ReferenceEquals(ProfileList.ItemsSource, items))
        {
            ProfileList.ItemsSource = items;
        }
        bool hasRows = connected && items.Count > 0;
        ProfileList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        if (!connected)
        {
            SummaryText.Text = Loc.T("profiles.error.coreDown");
            return;
        }
        ProfileItem? active = items.FirstOrDefault(item => item.Active);
        SummaryText.Text = active is null
            ? Loc.F("profiles.count.noneActive", items.Count)
            : Loc.F("profiles.count.summary", items.Count, active.Name, active.NodesText);
    }

    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void ShowDialogError(string message)
    {
        FormError.Text = message;
        FormError.IsVisible = true;
        FormSubmit.IsEnabled = true;
    }

    public void CloseDialog()
    {
        FormLayer.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormError.IsVisible = false;
        _renaming = null;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    /// <summary>The core's sentence, printed in the merge overlay instead of the form.</summary>
    public void ShowMergeError(string message)
    {
        MergeError.Text = message;
        MergeError.IsVisible = true;
        MergeSubmit.IsEnabled = true;
    }

    public void CloseMerge()
    {
        MergeLayer.IsVisible = false;
        MergeSubmit.IsEnabled = true;
        MergeError.IsVisible = false;
        _mergeTarget = null;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        _renaming = null;
        FormTitle.Text = Loc.T("profiles.new");
        FormHint.Text = Loc.T("profiles.empty.hint");
        FormSubmit.Content = Loc.T("profiles.create");
        FormName.Text = string.Empty;
        FormError.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormLayer.IsVisible = true;
        SizeDialogs();
        FormName.Focus();
    }

    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProfileItem item })
        {
            return;
        }
        _renaming = item;
        FormTitle.Text = Loc.T("profiles.renameDialog.title");
        FormHint.Text = Loc.T("profiles.renameDialog.note");
        FormSubmit.Content = Loc.T("common.save");
        FormName.Text = item.Name;
        FormError.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormLayer.IsVisible = true;
        SizeDialogs();
        FormName.Focus();
    }

    private void OnFormCancel(object? sender, RoutedEventArgs e) => CloseDialog();

    private void OnFormSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (FormName.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowDialogError(Loc.T("profiles.validation.nameEmpty"));
            return;
        }
        FormError.IsVisible = false;
        FormSubmit.IsEnabled = false;
        if (_renaming is { } item)
        {
            RenameRequested?.Invoke(this, (item, name));
        }
        else
        {
            CreateRequested?.Invoke(this, name);
        }
    }

    private void OnSwitch(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ProfileItem item })
        {
            SwitchRequested?.Invoke(this, item);
        }
    }

    private void OnMergeOpen(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProfileItem item })
        {
            return;
        }
        _mergeTarget = item;
        MergeTitle.Text = Loc.F("profiles.mergeTitle", item.Name);
        MergeBox.Text = item.Merge ?? string.Empty;
        MergeError.IsVisible = false;
        MergeSubmit.IsEnabled = true;
        MergeLayer.IsVisible = true;
        SizeDialogs();
        MergeBox.Focus();
    }

    private void OnMergeCancel(object? sender, RoutedEventArgs e) => CloseMerge();

    private void OnMergeSubmit(object? sender, RoutedEventArgs e)
    {
        if (_mergeTarget is not { } item)
        {
            CloseMerge();
            return;
        }
        // Empty text is a legitimate write: it clears the override. The core
        // decides the rest; its sentence comes back verbatim if the YAML is bad.
        MergeError.IsVisible = false;
        MergeSubmit.IsEnabled = false;
        MergeRequested?.Invoke(this, (item, MergeBox.Text ?? string.Empty));
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProfileItem item })
        {
            return;
        }
        _pendingDelete = item;
        ConfirmText.Text = Loc.F("profiles.confirmDelete", item.Name, item.NodesText);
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
        ConfirmDelete.IsEnabled = false;
        DeleteRequested?.Invoke(this, item);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

    private void SizeDialogs()
    {
        if (FormCard is null || ConfirmCard is null || MergeCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        FormCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
        MergeCard.MaxHeight = max;
    }
}