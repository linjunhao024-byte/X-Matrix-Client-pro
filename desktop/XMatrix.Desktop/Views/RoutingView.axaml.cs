using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The routing table. Owns no data: MainWindow keeps the list and feeds it in
/// via <see cref="Render"/>; this view raises intents and shows the core's own
/// sentences. Every mutation route answers the whole table, so the view never
/// edits its rows locally.
///
/// The group list is the one piece of context the view needs in order to show a
/// group action in words instead of an id; MainWindow feeds it through
/// <see cref="SetGroups"/> with an explicit "known" flag, because an unreadable
/// list is not an empty one.
/// </summary>
public partial class RoutingView : UserControl
{
    private RoutingRule? _editing;
    private RoutingRuleRow? _pendingDelete;
    private string _actionKind = "proxy";

    // The group list as of the last read, plus whether that read succeeded.
    private bool _groupsKnown;
    private IReadOnlyList<ProxyGroup> _groups = [];
    private string? _groupsError;
    private IReadOnlyDictionary<string, string> _groupNames =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private List<GroupOption> _groupOptions = [];

    private IReadOnlyList<ProcessInfo> _processes = [];

    // The last table Render was given. Kept so a group-list change can rebuild
    // the row words without waiting for the next full render: rows resolve
    // "策略组「家」" / "组 …（已不存在）" against that list, and the list often
    // arrives a moment after the page does.
    private IReadOnlyList<RoutingRule> _lastRules = [];
    private bool _hasRendered;

    public RoutingView()
    {
        InitializeComponent();
        FormKind.ItemsSource = RoutingMatchers.All;
        FormKind.SelectedIndex = 0;
        FormKind.SelectionChanged += (_, _) => ShowKindHint();
        FormGroup.SelectionChanged += (_, _) => UpdateGroupHint();
        PrepareGroupChoices(null);
    }

    public event EventHandler? RefreshRequested;

    /// <summary>Create when the rule has a fresh id, replace when it carries one.</summary>
    public event EventHandler<RoutingRule>? SaveRequested;

    public event EventHandler<string>? TestRequested;

    public event EventHandler<(string Id, int Delta)>? MoveRequested;

    public event EventHandler<string>? ToggleRequested;

    public event EventHandler<RoutingRule>? DeleteRequested;

    /// <summary>The picker opened; MainWindow answers with the process table (or its error).</summary>
    public event EventHandler? ProcessListRequested;

    /// <summary>
    /// Hand over the proxy-group list and whether the read succeeded. A failed
    /// read (<paramref name="known"/> false) keeps <paramref name="error"/> as the
    /// action area's sentence and must not be treated as "no groups exist".
    /// </summary>
    public void SetGroups(bool known, IReadOnlyList<ProxyGroup> groups, string? error)
    {
        _groupsKnown = known;
        _groups = groups;
        _groupsError = error;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (known)
        {
            foreach (var group in groups)
            {
                if (!string.IsNullOrEmpty(group.Id))
                {
                    names[group.Id] = group.Name;
                }
            }
        }
        _groupNames = names;

        // While the form is open, rebuild the choices but keep whatever the user
        // had picked (or the rule's own id when editing).
        string? keep = (FormGroup.SelectedItem as GroupOption)?.Id ?? _editing?.Action.GroupId;
        PrepareGroupChoices(FormLayer.IsVisible ? keep : null);

        // The table's action words depend on this list too. If it has already
        // been painted (page opened, then the read came back), rebuild the rows
        // now so they stop saying "not read" and start saying the group's name
        // (or that it is gone) without needing another refresh.
        if (_hasRendered)
        {
            RenderRows();
        }
    }

    public void Render(bool connected, IReadOnlyList<RoutingRule> rules)
    {
        _lastRules = rules;
        _hasRendered = true;
        RenderRows();

        bool hasRows = connected && _lastRules.Count > 0;
        RuleList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        if (!connected)
        {
            SummaryText.Text = Loc.T("routing.error.coreDown");
            return;
        }
        int enabled = rules.Count(rule => rule.Enabled);
        SummaryText.Text = rules.Count == 0
            ? Loc.T("routing.count.zero")
            : Loc.F("routing.count.summary", rules.Count, enabled);
    }

    /// <summary>
    /// Rebuild only the rows (not the counts/empty state) from the last table
    /// and the current group knowledge. Called by <see cref="Render"/> and again
    /// when <see cref="SetGroups"/> arrives after the page was already painted.
    /// </summary>
    private void RenderRows()
    {
        var rows = new List<RoutingRuleRow>(_lastRules.Count);
        for (var index = 0; index < _lastRules.Count; index++)
        {
            var rule = _lastRules[index];
            rows.Add(new RoutingRuleRow(
                rule,
                index,
                _lastRules.Count,
                RoutingActions.ActionText(rule.Action, _groupsKnown, _groupNames)));
        }
        RuleList.ItemsSource = rows;
    }

    /// <summary>Where the core's own sentence goes when a channel failed.</summary>
    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void ShowFormError(string message)
    {
        FormError.Text = message;
        FormError.IsVisible = true;
        FormSubmit.IsEnabled = true;
    }

    /// <summary>
    /// The tester's answer stays on the page next to the input: the core names
    /// the rule that matched (by name, not id) and the action it would take.
    /// A group action is resolved through the same words as the row.
    /// </summary>
    public void ShowTestResult(string domain, RuleTestResult result)
    {
        string? actionText = result.Action is { } action
            ? RoutingActions.ActionText(action, _groupsKnown, _groupNames)
            : null;
        TestText.Text = $"{domain} → {result.Describe(actionText)}";
        TestBar.IsVisible = true;
    }

    public void CloseForm()
    {
        FormLayer.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormError.IsVisible = false;
        PickerLayer.IsVisible = false;
        _editing = null;
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        ConfirmDelete.IsEnabled = true;
        _pendingDelete = null;
    }

    /// <summary>
    /// Disable the controls while a call is in flight. The list is disabled too:
    /// a second click would race the first one's answer.
    /// </summary>
    public void SetBusy(bool busy)
    {
        CreateButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        TestButton.IsEnabled = !busy;
        RuleList.IsEnabled = !busy;
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
        => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnTest(object? sender, RoutedEventArgs e)
    {
        string domain = (TestBox.Text ?? string.Empty).Trim();
        if (domain.Length == 0)
        {
            ShowNotice(Loc.T("routing.test.needDomain"), true);
            return;
        }
        TestRequested?.Invoke(this, domain);
    }

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        _editing = null;
        FormTitle.Text = Loc.T("routing.toolbar.new");
        FormSubmit.Content = Loc.T("common.save");
        FormName.Text = string.Empty;
        FormKind.SelectedIndex = 0;
        FormValue.Text = string.Empty;
        SetAction("proxy");
        PrepareGroupChoices(null);
        FormError.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormLayer.IsVisible = true;
        SizeDialogs();
        ShowKindHint();
        FormName.Focus();
    }

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RoutingRuleRow row })
        {
            return;
        }
        var rule = row.Rule;
        _editing = rule;
        FormTitle.Text = Loc.F("groups.titleEdit", rule.Name);
        FormName.Text = rule.Name;
        FormKind.SelectedItem = RoutingMatchers.Find(rule.Matcher.Kind);
        FormValue.Text = rule.Matcher.ValueText;
        SetAction(rule.Action.Kind);
        // A rule written by another client can point at a group this page has
        // not seen; PrepareGroupChoices keeps that id as a synthetic entry so a
        // save cannot silently rewrite the action.
        PrepareGroupChoices(rule.Action.GroupId);
        FormError.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormLayer.IsVisible = true;
        SizeDialogs();
        ShowKindHint();
        FormName.Focus();
    }

    private void OnFormCancel(object? sender, RoutedEventArgs e) => CloseForm();

    private void OnActionPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string label })
        {
            var kind = label == Loc.T("action.direct") ? "direct"
                : label == Loc.T("action.block") ? "block"
                : label == Loc.T("about.caps.groups") ? "group"
                : "proxy";
            SetAction(kind);
            PrepareGroupChoices((FormGroup.SelectedItem as GroupOption)?.Id);
        }
    }

    private void SetAction(string kind)
    {
        if (kind is not ("proxy" or "direct" or "block" or "group"))
        {
            kind = "proxy";
        }
        _actionKind = kind;
        SegProxy.Classes.Set("active", kind == "proxy");
        SegDirect.Classes.Set("active", kind == "direct");
        SegBlock.Classes.Set("active", kind == "block");
        SegGroup.Classes.Set("active", kind == "group");
        FormGroup.IsVisible = kind == "group";
        UpdateGroupHint();
    }

    /// <summary>
    /// Rebuild the group dropdown. <paramref name="keepId"/> is the group a rule
    /// already uses (null when creating); a missing id stays selectable so the
    /// editor never quietly turns a group action into something else.
    /// </summary>
    private void PrepareGroupChoices(string? keepId)
    {
        _groupOptions = RoutingActions.BuildOptions(_groupsKnown, _groups, keepId);
        FormGroup.ItemsSource = _groupOptions;
        FormGroup.SelectedItem = keepId is null
            ? null
            : _groupOptions.FirstOrDefault(option => option.Id == keepId);

        // With no list and nothing to keep there is nothing to pick: the action
        // is disabled and the sentence says where groups are made.
        SegGroup.IsEnabled = _groupOptions.Count > 0 || (_groupsKnown && _groups.Count > 0);
        UpdateGroupHint();
    }

    private void UpdateGroupHint()
    {
        if (!_groupsKnown)
        {
            FormGroupHint.Text = _groupsError ?? Loc.T("ruleEditor.groupUnreadShort");
            SetGroupHintError(true);
            FormGroupHint.IsVisible = true;
            return;
        }
        if (_groups.Count == 0 && _groupOptions.Count == 0)
        {
            FormGroupHint.Text = Loc.T("ruleEditor.groupNone");
            SetGroupHintError(false);
            FormGroupHint.IsVisible = true;
            return;
        }
        if (_actionKind != "group")
        {
            FormGroupHint.IsVisible = false;
            return;
        }
        SetGroupHintError(false);
        FormGroupHint.Text = FormGroup.SelectedItem is GroupOption option
            ? Loc.F("routing.rule.viaGroup", option.Name)
            : Loc.T("ruleEditor.groupNoPick");
        FormGroupHint.IsVisible = true;
    }

    private void SetGroupHintError(bool error)
    {
        FormGroupHint.Classes.Set("field-error", error);
        FormGroupHint.Classes.Set("muted", !error);
    }

    private void ShowKindHint()
    {
        if (FormKind.SelectedItem is MatcherKind kind)
        {
            FormValueHint.Text = kind.Hint;
            FormValue.Watermark = kind.Hint;
            // Only the process matcher has a table to pick from; the other nine
            // keep a free-text value box.
            PickProcessButton.IsVisible = kind.Kind == RoutingMatchers.ProcessKind;
        }
    }

    private void OnFormSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (FormName.Text ?? string.Empty).Trim();
        string value = (FormValue.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowFormError(Loc.T("routing.validation.name"));
            return;
        }
        if (value.Length == 0)
        {
            ShowFormError(Loc.T("routing.validation.value"));
            return;
        }
        if (FormKind.SelectedItem is not MatcherKind kind)
        {
            ShowFormError(Loc.T("routing.validation.kind"));
            return;
        }
        if (kind.Kind == "port"
            && (!int.TryParse(value, out int port) || port <= 0 || port > 65535))
        {
            ShowFormError(Loc.T("routing.validation.port"));
            return;
        }
        GroupOption? group = null;
        if (_actionKind == "group")
        {
            group = FormGroup.SelectedItem as GroupOption;
            if (group is null)
            {
                ShowFormError(Loc.T("routing.validation.group"));
                return;
            }
        }

        var rule = new RoutingRule
        {
            // The core keys upsert on the id and never mints one; a new rule
            // must bring its own (the Vue frontend used crypto.randomUUID()).
            Id = _editing?.Id ?? Guid.NewGuid().ToString(),
            Name = name,
            Enabled = _editing?.Enabled ?? true,
            Matcher = new RuleMatcher
            {
                Kind = kind.Kind,
                // port is a JSON number on the wire, every other kind a string.
                Value = kind.Kind == "port"
                    ? JsonSerializer.SerializeToElement(int.Parse(value, CultureInfo.InvariantCulture))
                    : JsonSerializer.SerializeToElement(value),
            },
            Action = new RuleAction
            {
                Kind = _actionKind,
                GroupId = _actionKind == "group" ? group!.Id : null,
            },
        };

        FormError.IsVisible = false;
        FormSubmit.IsEnabled = false;
        SaveRequested?.Invoke(this, rule);
    }

    // ---- process picker ---------------------------------------------------

    private void OnPickProcess(object? sender, RoutedEventArgs e)
    {
        ProcessFilter.Text = string.Empty;
        ProcessCount.Text = string.Empty;
        ProcessErrorBar.IsVisible = false;
        ProcessEmpty.IsVisible = false;
        ProcessList.IsVisible = false;
        ProcessList.ItemsSource = null;
        ProcessLoading.Text = Loc.T("process.loading");
        ProcessLoading.IsVisible = true;
        PickerLayer.IsVisible = true;
        SizeDialogs();
        ProcessFilter.Focus();
        ProcessListRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>One successful read. Filtering from here on is local.</summary>
    public void ShowProcesses(IReadOnlyList<ProcessInfo> processes)
    {
        _processes = processes;
        ProcessLoading.IsVisible = false;
        ProcessErrorBar.IsVisible = false;
        ProcessFilter.Text = string.Empty;
        ApplyProcessFilter();
    }

    /// <summary>The core's own sentence, never an empty list pretending "none".</summary>
    public void ShowProcessError(string message)
    {
        _processes = [];
        ProcessLoading.IsVisible = false;
        ProcessList.IsVisible = false;
        ProcessCount.Text = string.Empty;
        ProcessEmpty.IsVisible = false;
        ProcessErrorText.Text = message;
        ProcessErrorBar.IsVisible = true;
    }

    private void ApplyProcessFilter()
    {
        ProcessFilterResult result = RoutingProcesses.Filter(_processes, ProcessFilter.Text);
        ProcessList.ItemsSource = result.Rows;
        ProcessList.IsVisible = result.Rows.Count > 0;
        ProcessEmpty.IsVisible = result.Rows.Count == 0;
        ProcessEmpty.Text = _processes.Count == 0
            ? Loc.T("process.none")
            : Loc.T("process.empty");
        ProcessCount.Text = _processes.Count == 0
            ? string.Empty
            : result.Total > RoutingProcesses.MaxRows
                ? Loc.F("process.matchedTruncated", result.Total, RoutingProcesses.MaxRows)
                : Loc.F("process.matched", result.Total);
    }

    private void OnProcessFilterChanged(object? sender, TextChangedEventArgs e)
    {
        if (ProcessLoading.IsVisible || ProcessErrorBar.IsVisible)
        {
            return;
        }
        ApplyProcessFilter();
    }

    private void OnProcessPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ProcessOption option })
        {
            FormValue.Text = option.Name;
            ClosePicker();
        }
    }

    private void OnProcessCancel(object? sender, RoutedEventArgs e) => ClosePicker();

    private void ClosePicker()
    {
        PickerLayer.IsVisible = false;
    }

    // ---- row actions ------------------------------------------------------

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RoutingRuleRow row })
        {
            ToggleRequested?.Invoke(this, row.Id);
        }
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e) => Move(sender, -1, Loc.T("routing.move.up"));

    private void OnMoveDown(object? sender, RoutedEventArgs e) => Move(sender, 1, Loc.T("routing.move.down"));

    private void Move(object? sender, int delta, string direction)
    {
        if (sender is not Button { DataContext: RoutingRuleRow row })
        {
            return;
        }
        if ((delta < 0 && !row.CanMoveUp) || (delta > 0 && !row.CanMoveDown))
        {
            // The arrows are disabled at either end, so this is only reachable
            // if the table changed under the click. Say it instead of nothing.
            ShowNotice(Loc.F("routing.move.edge", row.Name, direction), true);
            return;
        }
        MoveRequested?.Invoke(this, (row.Id, delta));
    }

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RoutingRuleRow row })
        {
            return;
        }
        _pendingDelete = row;
        ConfirmText.Text = $"「{row.Name}」：{row.ConditionText} → {row.ActionText}";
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
        DeleteRequested?.Invoke(this, row.Rule);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

    /// <summary>
    /// No overlay may be taller than the page, or a short window would cut the
    /// buttons off. The inner ScrollViewer then scrolls the dialog.
    /// </summary>
    private void SizeDialogs()
    {
        if (FormCard is null || ConfirmCard is null || PickerCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        FormCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
        PickerCard.MaxHeight = max;
    }
}