using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The proxy-group page. Like every other page it owns no data: MainWindow feeds
/// rows in through <see cref="Render"/> and this view only raises intents.
///
/// One editor serves both create and edit. Editing keeps the group's existing
/// `enabled` / `selected` values because the upsert route replaces the whole row;
/// MainWindow re-reads those from the current list before it posts.
/// </summary>
public partial class GroupsView : UserControl
{
    private GroupRow? _editTarget;
    private GroupRow? _pendingDelete;
    private IReadOnlyList<NodeItem> _nodes = [];

    public GroupsView()
    {
        InitializeComponent();
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler<GroupDraft>? CreateRequested;

    public event EventHandler<GroupDraft>? UpdateRequested;

    public event EventHandler<string>? ToggleRequested;

    public event EventHandler<(string GroupId, string NodeId)>? SelectMemberRequested;

    public event EventHandler<string>? DelayRequested;

    public event EventHandler<string>? DeleteRequested;

    public void Render(bool connected, IReadOnlyList<GroupRow> rows, IReadOnlyList<NodeItem> nodes)
    {
        _nodes = nodes;
        GroupList.ItemsSource = rows;
        bool hasRows = connected && rows.Count > 0;
        GroupList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        if (!connected)
        {
            SummaryText.Text = Loc.T("groups.error.coreDown");
            return;
        }

        int enabled = rows.Count(row => row.Enabled);
        SummaryText.Text = rows.Count == 0
            ? Loc.T("groups.count.zero")
            : Loc.F("groups.count.summary", rows.Count, enabled, rows.Count - enabled, nodes.Count);
    }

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
        _editTarget = null;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    /// <summary>Disable everything that can start a core call.</summary>
    public void SetBusy(bool busy)
    {
        CreateButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        GroupList.IsEnabled = !busy;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        _editTarget = null;
        EditorTitle.Text = Loc.T("groups.toolbar.new");
        EditorName.Text = string.Empty;
        EditorKind.SelectedIndex = 0;
        EditorError.IsVisible = false;
        EditorSubmit.IsEnabled = true;
        FillMemberPicker(new HashSet<string>());
        EditorLayer.IsVisible = true;
        SizeDialogs();
        EditorName.Focus();
    }

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: GroupRow row })
        {
            return;
        }
        _editTarget = row;
        EditorTitle.Text = Loc.F("groups.titleEdit", row.Name);
        EditorName.Text = row.Name;
        EditorKind.SelectedIndex = KindIndex(row.Kind);
        EditorError.IsVisible = false;
        EditorSubmit.IsEnabled = true;
        FillMemberPicker(row.Members.Select(member => member.Id).ToHashSet());
        EditorLayer.IsVisible = true;
        SizeDialogs();
        EditorName.Focus();
    }

    private void OnEditorCancel(object? sender, RoutedEventArgs e) => CloseEditor();

    private void OnEditorSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (EditorName.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowEditorError(Loc.T("groups.validation.nameEmpty"));
            return;
        }

        string kind = KindTag(EditorKind.SelectedIndex);
        var members = new List<string>();
        foreach (var node in _nodes)
        {
            if (MemberPicker.SelectedItems is { } chosen && chosen.Contains(node))
            {
                members.Add(node.Id);
            }
        }
        if (members.Count == 0)
        {
            ShowEditorError(Loc.T("groups.validation.emptyMembers"));
            return;
        }

        EditorError.IsVisible = false;
        EditorSubmit.IsEnabled = false;
        var draft = new GroupDraft(_editTarget?.Id, name, kind, members);
        if (_editTarget is null)
        {
            CreateRequested?.Invoke(this, draft);
        }
        else
        {
            UpdateRequested?.Invoke(this, draft);
        }
    }

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GroupRow row })
        {
            ToggleRequested?.Invoke(this, row.Id);
        }
    }

    private void OnSelectMember(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GroupMember member })
        {
            SelectMemberRequested?.Invoke(this, (member.GroupId, member.Id));
        }
    }

    private void OnDelay(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GroupRow row })
        {
            DelayRequested?.Invoke(this, row.Id);
        }
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: GroupRow row })
        {
            return;
        }
        _pendingDelete = row;
        ConfirmText.Text = $"「{row.Name}」（{row.KindLabel} · {row.MembersText}）";
        ConfirmDelete.IsEnabled = true;
        ConfirmLayer.IsVisible = true;
        SizeDialogs();
    }

    private void OnConfirmCancel(object? sender, RoutedEventArgs e) => CloseConfirm();

    private void OnConfirmDelete(object? sender, RoutedEventArgs e)
    {
        if (_pendingDelete is not { } row)
        {
            CloseConfirm();
            return;
        }
        ConfirmDelete.IsEnabled = false;
        DeleteRequested?.Invoke(this, row.Id);
    }

    /// <summary>
    /// Fill the node picker and pre-select the current members. Order comes from
    /// the node list, so the result is stable regardless of click order; the
    /// core keeps members in the array order it is given.
    /// </summary>
    private void FillMemberPicker(IReadOnlySet<string> memberIds)
    {
        MemberPicker.ItemsSource = _nodes;
        if (MemberPicker.SelectedItems is not { } selected)
        {
            return;
        }
        selected.Clear();
        foreach (var node in _nodes)
        {
            if (memberIds.Contains(node.Id))
            {
                selected.Add(node);
            }
        }
    }

    private static int KindIndex(string kind) => kind switch
    {
        "url-test" => 1,
        "fallback" => 2,
        "load-balance" => 3,
        _ => 0,
    };

    private static string KindTag(int index) => index switch
    {
        1 => "url-test",
        2 => "fallback",
        3 => "load-balance",
        _ => "select",
    };

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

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
