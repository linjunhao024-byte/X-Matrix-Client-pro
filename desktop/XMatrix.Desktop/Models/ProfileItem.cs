using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /profile/profiles_list`. `nodes` is the number of nodes the
/// profile resolves to, `active` says the core is currently running on it.
/// `merge` is raw YAML that gets merged into the kernel config's top level; the
/// core sends it back, so the editor can prefill instead of blind-writing.
/// </summary>
public sealed class ProfileItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("nodes")]
    public int Nodes { get; set; }

    [JsonPropertyName("merge")]
    public string? Merge { get; set; }

    public bool ActiveBadgeVisible => Active;

    public string NodesText => Loc.F("tray.tooltipNodes", Nodes);

    public bool CanSwitch => !Active;

    public string SwitchLabel => Active ? Loc.T("profiles.active") : Loc.T("profiles.useAction");

    public bool HasMerge => MergeLineCount > 0;

    /// <summary>Non-blank lines; a trailing newline from the text box is not a line.</summary>
    public int MergeLineCount => string.IsNullOrEmpty(Merge)
        ? 0
        : Merge.Split('\n').Count(line => line.Trim().Length > 0);

    public string MergeText => HasMerge
        ? Loc.F("profiles.mergeHas", MergeLineCount)
        : Loc.T("profiles.mergeNone");

    // UIA ids for the row's buttons (J2 I-12). Rows are re-created on each render.
    public string MergeAutomationId => $"profile-merge-{Id}";

    public string UseAutomationId => $"profile-use-{Id}";

    public string RenameAutomationId => $"profile-rename-{Id}";

    public string DeleteAutomationId => $"profile-delete-{Id}";

    public override string ToString() => Name;
}

/// <summary>What `POST /profile/profile_switch` reports after moving the core.</summary>
public sealed record SwitchReport(
    ProfileItem Active,
    bool Restarted,
    bool Stopped,
    string? Note);