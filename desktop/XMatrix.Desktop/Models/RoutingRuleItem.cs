using System.Text.Json;
using System.Text.Json.Serialization;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /routing/list_rules`, mirroring the Rust `RoutingRule`.
///
/// The matcher is an internally tagged enum on the wire:
/// `{"kind": "domain_suffix", "value": "example.com"}`. `value` is a string for
/// every kind except `port`, which is a u16, so it stays a
/// <see cref="JsonElement"/> here and display text is derived from it.
/// </summary>
public sealed class RoutingRule
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("matcher")]
    public RuleMatcher Matcher { get; set; } = new();

    [JsonPropertyName("action")]
    public RuleAction Action { get; set; } = new();

    /// <summary>UIA reads a container's name from ToString() (see NodeItem).</summary>
    public override string ToString() => Name;
}

/// <summary>The condition half of a rule: one of ten kinds plus its value.</summary>
public sealed class RuleMatcher
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "domain_suffix";

    [JsonPropertyName("value")]
    public JsonElement Value { get; set; }

    public string ValueText => Value.ValueKind switch
    {
        JsonValueKind.String => Value.GetString() ?? string.Empty,
        JsonValueKind.Number => Value.GetRawText(),
        JsonValueKind.Undefined or JsonValueKind.Null => string.Empty,
        // Anything else would be a core change we have not seen; print it raw
        // rather than invent a shape.
        _ => Value.GetRawText(),
    };

    public string KindLabel => RoutingMatchers.LabelOf(Kind);

    public string ConditionText => $"{KindLabel} {ValueText}";
}

/// <summary>
/// The action half: `{"kind":"proxy"}` / `{"kind":"direct"}` /
/// `{"kind":"block"}` / `{"kind":"group","group_id":"g-load"}`. All four are
/// offered by the editor; a group action carries the chosen group's id.
/// </summary>
public sealed class RuleAction
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "proxy";

    [JsonPropertyName("group_id")]
    public string? GroupId { get; set; }

    public bool IsProxy => Kind == "proxy";

    public bool IsDirect => Kind == "direct";

    public bool IsBlock => Kind == "block";

    public bool IsGroup => Kind == "group";

    public string KindLabel => Kind switch
    {
        "proxy" => "代理",
        "direct" => "直连",
        "block" => "拦截",
        "group" => $"策略组 {GroupId}",
        _ => Kind,
    };
}

/// <summary>
/// One entry of the action's group dropdown. <see cref="Name"/> is what UIA and
/// the ComboBox print; <see cref="Id"/> is what `{"kind":"group","group_id":…}`
/// sends. The two are deliberately separate: the name is display, the id is the
/// contract.
/// </summary>
public sealed record GroupOption(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// The pure part of the routing action UI: which words a rule row shows and
/// which choices the group dropdown gets. Kept out of the view so both can be
/// tested without a window (and so the "group no longer exists" wording has one
/// home).
/// </summary>
public static class RoutingActions
{
    /// <summary>
    /// The row/dialog words for an action. <paramref name="groupsKnown"/> is
    /// false when the last `group/list_groups` call failed: an unknown list must
    /// not be read as "the group was deleted", so it says so instead.
    /// </summary>
    public static string ActionText(
        RuleAction action,
        bool groupsKnown,
        IReadOnlyDictionary<string, string>? groupNames)
    {
        if (!action.IsGroup)
        {
            return action.KindLabel;
        }
        string id = action.GroupId ?? string.Empty;
        if (id.Length == 0)
        {
            return "策略组（这条规则没带组 id）";
        }
        if (!groupsKnown)
        {
            return $"组 {id}（这次没读到组列表）";
        }
        if (groupNames is not null
            && groupNames.TryGetValue(id, out string? name)
            && !string.IsNullOrEmpty(name))
        {
            return $"策略组「{name}」";
        }
        return $"组 {id}（已不存在）";
    }

    /// <summary>
    /// The dropdown choices, in the core's order. A rule written elsewhere (or
    /// whose group was deleted outside this app) keeps its dangling id as a
    /// synthetic entry: the editor must not silently rewrite the id to nothing.
    /// </summary>
    public static List<GroupOption> BuildOptions(
        bool groupsKnown,
        IReadOnlyList<ProxyGroup> groups,
        string? keepId)
    {
        var options = new List<GroupOption>(groups.Count + 1);
        if (groupsKnown)
        {
            foreach (var group in groups)
            {
                options.Add(new GroupOption(group.Id, group.Name));
            }
        }
        if (!string.IsNullOrEmpty(keepId) && options.All(option => option.Id != keepId))
        {
            options.Add(new GroupOption(
                keepId,
                groupsKnown ? $"组 {keepId}（已不存在）" : $"组 {keepId}（这次没读到组列表）"));
        }
        return options;
    }
}

/// <summary>
/// The bare object `POST /routing/test_domain` answers. `rule` is the matched
/// rule's *name*; a null action means nothing matched; `skipped` counts the
/// enabled rules this test could not decide (geoip / port / process).
/// </summary>
public sealed class RuleTestResult
{
    [JsonPropertyName("rule")]
    public string? Rule { get; set; }

    [JsonPropertyName("action")]
    public RuleAction? Action { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }

    /// <summary>One sentence in the core's own terms, skipped count included.</summary>
    /// <param name="actionText">
    /// The resolved words for a group action ("策略组「x」" / "组 …（已不存在）").
    /// Null keeps <see cref="RuleAction.KindLabel"/>, which has no group list to
    /// resolve against.
    /// </param>
    public string Describe(string? actionText = null)
    {
        string hit = Action is { } action
            ? $"命中「{Rule}」→ {actionText ?? action.KindLabel}"
            : "没有命中任何规则，走默认出口";
        return Skipped > 0
            ? $"{hit}（另有 {Skipped} 条规则只看域名判断不了，已跳过）"
            : hit;
    }
}

/// <summary>
/// A list row: the rule plus its position, because "上移/下移" needs to know
/// whether this is the first or the last row and buttons at an end are disabled
/// instead of failing silently.
/// </summary>
public sealed class RoutingRuleRow
{
    private readonly RoutingRule _rule;

    public RoutingRuleRow(RoutingRule rule, int index, int count, string actionText)
    {
        _rule = rule;
        _actionText = actionText;
        Index = index;
        Count = count;
    }

    private readonly string _actionText;

    public int Index { get; }

    public int Count { get; }

    public RoutingRule Rule => _rule;

    public string Id => _rule.Id;

    public string Name => _rule.Name;

    public string Ordinal => (Index + 1).ToString("00");

    public string ConditionText => _rule.Matcher.ConditionText;

    public RuleAction Action => _rule.Action;

    /// <summary>
    /// The action in words, resolved against the group list when the row was
    /// built: a name for a live group, `组 …（已不存在）` for a dangling id, and
    /// "not read this time" when the list itself failed.
    /// </summary>
    public string ActionText => _actionText;

    public bool Enabled => _rule.Enabled;

    public bool DisabledBadgeVisible => !_rule.Enabled;

    public string ToggleLabel => _rule.Enabled ? "停用" : "启用";

    public string StateText => _rule.Enabled ? "启用中" : "已停用";

    public bool CanMoveUp => Index > 0;

    public bool CanMoveDown => Index < Count - 1;

    // UIA ids for the row's buttons (J2 I-12). A constant id inside an ItemsControl
    // collapses to one UIA element, so each row carries its rule id. These rows are
    // rebuilt on every render (RoutingView.Render creates a new list), so there is no
    // stale-container case that would need PropertyChanged here.
    public string ToggleAutomationId => $"rule-toggle-{Id}";

    public string MoveUpAutomationId => $"rule-move-up-{Id}";

    public string MoveDownAutomationId => $"rule-move-down-{Id}";

    public string EditAutomationId => $"rule-edit-{Id}";

    public string DeleteAutomationId => $"rule-delete-{Id}";
}

/// <summary>One selectable matcher kind: the wire `kind`, its Chinese label and a value hint.</summary>
public sealed record MatcherKind(string Kind, string Label, string Hint)
{
    /// <summary>UIA and the ComboBox both print this.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// The ten matcher kinds the core accepts, in the order they read best. This is
/// the core's list (`RuleMatcher` in src-tauri), not the nine the task brief
/// guessed: there is no plain `domain`, and `rule_set` is a tenth kind.
/// </summary>
public static class RoutingMatchers
{
    /// <summary>
    /// The wire kind for a process matcher. It is `process_name`, not `process`:
    /// the core's `RuleMatcher` is a serde enum with
    /// `#[serde(rename_all = "snake_case")]`, so `process` is rejected as an
    /// unknown variant. The shell used to offer the wrong token, which made
    /// every process rule fail at upsert time.
    /// </summary>
    public const string ProcessKind = "process_name";

    public static readonly MatcherKind[] All =
    [
        new("domain_suffix", "域名后缀", "example.com（含所有子域）"),
        new("domain_keyword", "域名关键词", "ad（域名里含这个词就命中）"),
        new("domain_full", "完整域名", "www.example.com（完全相等）"),
        new("domain_regex", "域名正则", "^ads?\\.example\\.com$"),
        new("geosite", "域名分类", "category-ads-all"),
        new("ip_cidr", "IP 段", "192.168.0.0/16"),
        new("geoip", "地区", "cn"),
        new("port", "端口", "443（只能是数字）"),
        new("process_name", "进程", "chrome.exe"),
        new("rule_set", "规则集", "规则集的名字（先建规则集）"),
    ];

    public static string LabelOf(string kind)
        => All.FirstOrDefault(item => item.Kind == kind)?.Label ?? kind;

    public static MatcherKind Find(string kind)
        => All.FirstOrDefault(item => item.Kind == kind) ?? All[0];

    public static string HintOf(string kind) => Find(kind).Hint;
}