using System.Text.Json.Serialization;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /profile/profiles_list`. `nodes` is the number of nodes the
/// profile resolves to, `active` says the core is currently running on it.
/// `merge` is raw YAML; this slice only reports whether it is set, the editor
/// lands in slice 3.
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

    public string NodesText => $"{Nodes} 个节点";

    public bool CanSwitch => !Active;

    public string SwitchLabel => Active ? "使用中" : "使用";

    public bool HasMerge => !string.IsNullOrEmpty(Merge);

    public string MergeText => HasMerge
        ? "合并覆盖：有自定义 YAML（编辑在切片 3）"
        : "合并覆盖：无（编辑在切片 3）";

    public override string ToString() => Name;
}

/// <summary>What `POST /profile/profile_switch` reports after moving the core.</summary>
public sealed record SwitchReport(
    ProfileItem Active,
    bool Restarted,
    bool Stopped,
    string? Note);