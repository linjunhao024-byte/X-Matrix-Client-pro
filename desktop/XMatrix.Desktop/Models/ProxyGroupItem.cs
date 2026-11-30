using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /group/list_groups`, exactly as the core serialises a
/// `domain::ProxyGroup`: id, name, enabled, kind (kebab-case), the ordered node
/// ids in `members`, and the id `selected` for a Select group.
///
/// The wire strings for `kind` are `select` / `url-test` / `fallback` /
/// `load-balance` — note "load-balance", not "load_balance" or "balance".
/// </summary>
public sealed class ProxyGroup
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "select";

    /// <summary>Node ids, in the order the user arranged them.</summary>
    [JsonPropertyName("members")]
    public List<string> Members { get; set; } = [];

    /// <summary>Which member a Select group uses; null means the first one.</summary>
    [JsonPropertyName("selected")]
    public string? Selected { get; set; }

    /// <summary>Stable label for `kind`; falls back to the raw token, never blank.</summary>
    public static string KindLabelOf(string kind) => kind switch
    {
        "select" => Loc.T("groups.kind.select"),
        "url-test" => Loc.T("settings.autoTest"),
        "fallback" => Loc.T("groups.kind.fallbackShort"),
        "load-balance" => Loc.T("groups.kind.loadBalance"),
        _ => kind,
    };
}

/// <summary>One member of a group, with the node name resolved against `/nodes`.</summary>
public sealed class GroupMember
{
    /// <summary>The owning group, so a row button knows which group to tell the core about.</summary>
    public string GroupId { get; init; } = string.Empty;

    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>The member a Select group is currently using.</summary>
    public bool IsCurrent { get; init; }

    public bool ShowCurrent => IsCurrent;

    /// <summary>
    /// UIA id for the member's 「选它」 button (J2 I-12). A member is only unique
    /// within its group, so the id carries both keys: group-select-&lt;group&gt;-&lt;node&gt;.
    /// </summary>
    public string SelectAutomationId => $"group-select-{GroupId}-{Id}";
}

/// <summary>
/// A group card's view-model. The raw <see cref="ProxyGroup"/> only holds node
/// ids; this resolves them to names once per render so the XAML binds to text.
/// </summary>
public sealed class GroupRow
{
    public required ProxyGroup Group { get; init; }

    public required IReadOnlyList<GroupMember> Members { get; init; }

    public string Id => Group.Id;

    public string Name => Group.Name;

    public bool Enabled => Group.Enabled;

    public string Kind => Group.Kind;

    public string KindLabel => ProxyGroup.KindLabelOf(Group.Kind);

    public string ToggleLabel => Enabled ? Loc.T("routing.disable") : Loc.T("sub.editor.enabled");

    public bool DisabledBadgeVisible => !Enabled;

    public bool HasMembers => Members.Count > 0;

    public string MembersText => Members.Count == 0 ? Loc.T("groups.members.none") : Loc.F("groups.members.count", Members.Count);

    /// <summary>Name of the member a Select group currently uses, or "—".</summary>
    public string CurrentText
    {
        get
        {
            foreach (var member in Members)
            {
                if (member.IsCurrent)
                {
                    return member.Name;
                }
            }
            return "—";
        }
    }

    /// <summary>Loc.T("groups.header.current") only means something for a Select group; say so the rest of the time.</summary>
    public string SelectionHint => Group.Kind == "select"
        ? Loc.T("groups.hint.select")
        : Loc.F("groups.hint.auto", KindLabel);

    // UIA ids for the card's buttons (J2 I-12), derived from the group's primary key.
    public string ToggleAutomationId => $"group-toggle-{Id}";

    public string EditAutomationId => $"group-edit-{Id}";

    public string DeleteAutomationId => $"group-delete-{Id}";

    public string DelayAutomationId => $"group-delay-{Id}";
}

/// <summary>What the editor submits, for both create (new id) and edit (existing id).</summary>
public sealed record GroupDraft(string? Id, string Name, string Kind, IReadOnlyList<string> Members);
