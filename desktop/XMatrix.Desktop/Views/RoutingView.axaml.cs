using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The routing table. Owns no data: MainWindow keeps the list and feeds it in
/// via <see cref="Render"/>; this view raises intents and shows the core's own
/// sentences. Every mutation route answers the whole table, so the view never
/// edits its rows locally.
/// </summary>
public partial class RoutingView : UserControl
{
    private RoutingRule? _editing;
    private RoutingRuleRow? _pendingDelete;
    private string _actionKind = "proxy";

    public RoutingView()
    {
        InitializeComponent();
        FormKind.ItemsSource = RoutingMatchers.All;
        FormKind.SelectedIndex = 0;
        FormKind.SelectionChanged += (_, _) => ShowKindHint();
    }

    public event EventHandler? RefreshRequested;

    /// <summary>Create when the rule has a fresh id, replace when it carries one.</summary>
    public event EventHandler<RoutingRule>? SaveRequested;

    public event EventHandler<string>? TestRequested;

    public event EventHandler<(string Id, int Delta)>? MoveRequested;

    public event EventHandler<string>? ToggleRequested;

    public event EventHandler<RoutingRule>? DeleteRequested;

    public void Render(bool connected, IReadOnlyList<RoutingRule> rules)
    {
        var rows = new List<RoutingRuleRow>(rules.Count);
        for (var index = 0; index < rules.Count; index++)
        {
            rows.Add(new RoutingRuleRow(rules[index], index, rules.Count));
        }
        RuleList.ItemsSource = rows;

        bool hasRows = connected && rows.Count > 0;
        RuleList.IsVisible = hasRows;
        EmptyState.IsVisible = !hasRows;

        if (!connected)
        {
            SummaryText.Text = "core 未连接，读不到分流规则。";
            return;
        }
        int enabled = rules.Count(rule => rule.Enabled);
        SummaryText.Text = rules.Count == 0
            ? "0 条规则"
            : $"{rules.Count} 条规则 · {enabled} 条启用";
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
    /// </summary>
    public void ShowTestResult(string domain, RuleTestResult result)
    {
        TestText.Text = $"{domain} → {result.Describe()}";
        TestBar.IsVisible = true;
    }

    public void CloseForm()
    {
        FormLayer.IsVisible = false;
        FormSubmit.IsEnabled = true;
        FormError.IsVisible = false;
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
            ShowNotice("先填一个域名，例如 a.example.com。", true);
            return;
        }
        TestRequested?.Invoke(this, domain);
    }

    private void OnCreateOpen(object? sender, RoutedEventArgs e)
    {
        _editing = null;
        FormTitle.Text = "新建规则";
        FormSubmit.Content = "保存";
        FormName.Text = string.Empty;
        FormKind.SelectedIndex = 0;
        FormValue.Text = string.Empty;
        SetAction("proxy");
        FormActionHint.IsVisible = false;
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
        FormTitle.Text = $"编辑「{rule.Name}」";
        FormName.Text = rule.Name;
        FormKind.SelectedItem = RoutingMatchers.Find(rule.Matcher.Kind);
        FormValue.Text = rule.Matcher.ValueText;
        SetAction(rule.Action.Kind);
        // A rule written by another client can point at a proxy group, which
        // this slice cannot pick from. Saying so is better than silently
        // rewriting it to 代理.
        FormActionHint.Text = rule.Action.IsGroup
            ? $"这条规则原本走{rule.Action.KindLabel}，选上面任一动作就会改掉它。"
            : string.Empty;
        FormActionHint.IsVisible = rule.Action.IsGroup;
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
            SetAction(label switch
            {
                "直连" => "direct",
                "拦截" => "block",
                _ => "proxy",
            });
        }
    }

    private void SetAction(string kind)
    {
        _actionKind = kind;
        SegProxy.Classes.Set("active", kind == "proxy");
        SegDirect.Classes.Set("active", kind == "direct");
        SegBlock.Classes.Set("active", kind == "block");
    }

    private void ShowKindHint()
    {
        if (FormKind.SelectedItem is MatcherKind kind)
        {
            FormValueHint.Text = kind.Hint;
            FormValue.Watermark = kind.Hint;
        }
    }

    private void OnFormSubmit(object? sender, RoutedEventArgs e)
    {
        string name = (FormName.Text ?? string.Empty).Trim();
        string value = (FormValue.Text ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ShowFormError("规则名不能为空。");
            return;
        }
        if (value.Length == 0)
        {
            ShowFormError("条件值不能为空。");
            return;
        }
        if (FormKind.SelectedItem is not MatcherKind kind)
        {
            ShowFormError("先选一个条件类型。");
            return;
        }
        if (kind.Kind == "port"
            && (!int.TryParse(value, out int port) || port <= 0 || port > 65535))
        {
            ShowFormError("端口要填 1-65535 的数字。");
            return;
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
                GroupId = _actionKind == "group" ? _editing?.Action.GroupId : null,
            },
        };

        FormError.IsVisible = false;
        FormSubmit.IsEnabled = false;
        SaveRequested?.Invoke(this, rule);
    }

    private void OnToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RoutingRuleRow row })
        {
            ToggleRequested?.Invoke(this, row.Id);
        }
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e) => Move(sender, -1, "上");

    private void OnMoveDown(object? sender, RoutedEventArgs e) => Move(sender, 1, "下");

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
            ShowNotice($"「{row.Name}」已经是最{direction}一条了。", true);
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
    /// Neither overlay may be taller than the page, or a short window would cut
    /// the buttons off. The inner ScrollViewer then scrolls the form.
    /// </summary>
    private void SizeDialogs()
    {
        if (FormCard is null || ConfirmCard is null)
        {
            return;
        }
        double max = Math.Max(180, Bounds.Height - 32);
        FormCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
    }
}