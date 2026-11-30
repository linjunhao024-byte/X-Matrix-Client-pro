using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The rule-set list plus the geo-data section. Like the other pages it owns no
/// data: MainWindow feeds it in and this view raises intents.
/// </summary>
public partial class RuleSetsView : UserControl
{
    private RuleSet? _pendingDelete;
    private RuleSet? _bodyTarget;
    private RuleSet? _renameTarget;

    public RuleSetsView()
    {
        InitializeComponent();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<(string Name, string Url)>? CreateRequested;

    public event EventHandler<string>? ToggleRequested;

    public event EventHandler<string>? RefreshSetRequested;

    public event EventHandler<(string Id, string Text)>? SetTextRequested;

    public event EventHandler<(RuleSet Set, string Name, string Url)>? RenameRequested;

    public event EventHandler<RuleSet>? DeleteRequested;

    public event EventHandler? UpdateGeoRequested;

    public void Render(
        bool connected,
        IReadOnlyList<RuleSet> sets,
        IReadOnlyList<GeoAsset> assets)
    {
        RuleSetList.ItemsSource = sets;
        bool hasRows = connected && sets.Count > 0;
        RuleSetList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        GeoList.ItemsSource = assets;

        if (!connected)
        {
            SummaryText.Text = Loc.T("rs.error.coreDown");
            GeoSummary.Text = Loc.T("rs.geo.error.coreDown");
            return;
        }

        int local = sets.Count(set => set.IsLocal);
        int remote = sets.Count - local;
        int entries = sets.Sum(set => set.EntryCount);
        SummaryText.Text = sets.Count == 0
            ? Loc.T("rs.count.zero")
            : Loc.F("rs.count.summary", sets.Count, local, remote, entries);

        int present = assets.Count(asset => asset.Exists);
        GeoSummary.Text = assets.Count == 0
            ? Loc.T("rs.geo.notReported")
            : Loc.F("rs.geo.readyCount", present, assets.Count);
    }

    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void ShowTextError(string message)
    {
        TextError.Text = message;
        TextError.IsVisible = true;
        TextSubmit.IsEnabled = true;
    }

    public void ShowRenameError(string message)
    {
        RenameError.Text = message;
        RenameError.IsVisible = true;
        RenameSubmit.IsEnabled = true;
    }

    public void ShowCreateError(string message)
    {
        CreateError.Text = message;
        CreateError.IsVisible = true;
        CreateSubmit.IsEnabled = true;
    }

    public void CloseCreate()
    {
        CreateLayer.IsVisible = false;
        CreateSubmit.IsEnabled = true;
        CreateError.IsVisible = false;
    }

    public void CloseText()
    {
        TextLayer.IsVisible = false;
        TextSubmit.IsEnabled = true;
        TextError.IsVisible = false;
        _bodyTarget = null;
    }

    public void CloseRename()
    {
        RenameLayer.IsVisible = false;
        RenameSubmit.IsEnabled = true;
        RenameError.IsVisible = false;
        _renameTarget = null;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    /// <summary>
    /// Disable everything that can start a call. The geo download is the one
    /// action that runs for minutes, so a second click on it is the worst case.
    /// </summary>
    public void SetBusy(bool busy)
    {
        CreateButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        UpdateGeoButton.IsEnabled = !busy;
        RuleSetList.IsEnabled = !busy;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        CreateName.Text = string.Empty;
        CreateUrl.Text = string.Empty;
        CreateError.IsVisible = false;
        CreateSubmit.IsEnabled = true;
        CreateLayer.IsVisible = true;
        SizeDialogs();
        CreateName.Focus();
    }

    private void OnCreateCancel(object? sender, RoutedEventArgs e) => CloseCreate();

    private void OnCreateSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (CreateName.Text ?? string.Empty).Trim();
        string url = (CreateUrl.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowCreateError(Loc.T("rs.validation.nameEmpty"));
            return;
        }
        if (url.Length > 0 && !IsHttpUrl(url))
        {
            ShowCreateError(Loc.T("rs.validation.urlScheme"));
            return;
        }
        CreateError.IsVisible = false;
        CreateSubmit.IsEnabled = false;
        CreateRequested?.Invoke(this, (name, url));
    }

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RuleSet set })
        {
            ToggleRequested?.Invoke(this, set.Id);
        }
    }

    private void OnRefreshRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RuleSet set })
        {
            RefreshSetRequested?.Invoke(this, set.Id);
        }
    }

    private void OnEditBody(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RuleSet set })
        {
            return;
        }
        _bodyTarget = set;
        TextTitle.Text = Loc.F("rs.sets.editBody", set.Name);
        // The core returns entry_count but never the body itself, so there is
        // nothing to prefill; saying that is the only honest option.
        TextHint.Text = Loc.F("rs.sets.bodyNote1", set.EntryCount)
            + Loc.T("rs.sets.bodyNote2")
            + Loc.T("rs.sets.bodyFormat");
        BodyBox.Text = string.Empty;
        TextError.IsVisible = false;
        TextSubmit.IsEnabled = true;
        TextLayer.IsVisible = true;
        SizeDialogs();
        BodyBox.Focus();
    }

    private void OnTextCancel(object? sender, RoutedEventArgs e) => CloseText();

    private void OnTextSubmit(object? sender, RoutedEventArgs e)
    {
        if (_bodyTarget is not { } set)
        {
            CloseText();
            return;
        }
        // Empty text is sent on purpose: the core's own sentence ("这份列表里
        // 没有任何能识别的规则") is the honest answer, not a local guess.
        string text = BodyBox.Text ?? string.Empty;
        TextError.IsVisible = false;
        TextSubmit.IsEnabled = false;
        SetTextRequested?.Invoke(this, (set.Id, text));
    }

    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RuleSet set })
        {
            return;
        }
        _renameTarget = set;
        RenameTitle.Text = Loc.F("rs.sets.renameTo", set.Name);
        RenameName.Text = set.Name;
        RenameUrl.Text = set.IsRemote ? set.Url : string.Empty;
        RenameUrl.IsEnabled = set.IsRemote;
        RenameError.IsVisible = false;
        RenameSubmit.IsEnabled = true;
        RenameLayer.IsVisible = true;
        SizeDialogs();
        RenameName.Focus();
    }

    private void OnRenameCancel(object? sender, RoutedEventArgs e) => CloseRename();

    private void OnRenameSubmit(object? sender, RoutedEventArgs e)
    {
        if (_renameTarget is not { } set)
        {
            CloseRename();
            return;
        }
        string name = (RenameName.Text ?? string.Empty).Trim();
        string url = set.IsRemote ? (RenameUrl.Text ?? string.Empty).Trim() : string.Empty;
        if (name.Length == 0)
        {
            ShowRenameError(Loc.T("rs.validation.nameEmpty"));
            return;
        }
        if (set.IsRemote && !IsHttpUrl(url))
        {
            ShowRenameError(Loc.T("rs.validation.remoteUrlScheme"));
            return;
        }
        if (name == set.Name && url == set.Url)
        {
            CloseRename();
            return;
        }
        RenameError.IsVisible = false;
        RenameSubmit.IsEnabled = false;
        RenameRequested?.Invoke(this, (set, name, url));
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RuleSet set })
        {
            return;
        }
        _pendingDelete = set;
        ConfirmText.Text = $"「{set.Name}」（{set.MetaText}）";
        ConfirmDelete.IsEnabled = true;
        ConfirmLayer.IsVisible = true;
        SizeDialogs();
    }

    private void OnConfirmCancel(object? sender, RoutedEventArgs e) => CloseConfirm();

    private void OnConfirmDelete(object? sender, RoutedEventArgs e)
    {
        if (_pendingDelete is not { } set)
        {
            CloseConfirm();
            return;
        }
        ConfirmDelete.IsEnabled = false;
        DeleteRequested?.Invoke(this, set);
    }

    private void OnUpdateGeo(object? sender, RoutedEventArgs e)
    {
        UpdateGeoButton.IsEnabled = false;
        UpdateGeoRequested?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsHttpUrl(string url)
        => url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
           || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

    private void SizeDialogs()
    {
        if (CreateCard is null || TextCard is null || RenameCard is null || ConfirmCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        CreateCard.MaxHeight = max;
        TextCard.MaxHeight = max;
        RenameCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
    }
}