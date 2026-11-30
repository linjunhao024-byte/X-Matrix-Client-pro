using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /ruleset/list_rule_sets`, mirroring the Rust `RuleSet`.
/// `source` is "local" or "remote": a local set's body is edited in this app, a
/// remote set is fetched from `url`. The core never returns the body — only
/// `entry_count` — so the editor opens empty and says the save replaces it.
/// </summary>
public sealed class RuleSet
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("source")]
    public string Source { get; set; } = "local";

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("update_interval_minutes")]
    public int UpdateIntervalMinutes { get; set; }

    [JsonPropertyName("updated_at_ms")]
    public double? UpdatedAtMs { get; set; }

    [JsonPropertyName("entry_count")]
    public int EntryCount { get; set; }

    [JsonPropertyName("last_error")]
    public string? LastError { get; set; }

    public override string ToString() => Name;

    public bool IsLocal => Source == "local";

    public bool IsRemote => Source == "remote";

    public string SourceText => IsLocal ? Loc.T("rs.source.local") : Loc.T("rs.source.remote");

    public string EntryText => Loc.F("rs.entryCount", EntryCount);

    public string UrlText => IsRemote
        ? Url
        : Loc.T("rs.local.note");

    public bool HasError => !string.IsNullOrEmpty(LastError);

    public string ErrorText => LastError ?? string.Empty;

    public bool DisabledBadgeVisible => !Enabled;

    public string ToggleLabel => Enabled ? Loc.T("routing.disable") : Loc.T("sub.editor.enabled");

    public string UpdatedText => UpdatedAtMs is double milliseconds
        ? Loc.F("rs.updatedAt", DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds).ToLocalTime().ToString("MM-dd HH:mm"))
        : Loc.T("rs.neverUpdated");

    public string MetaText => $"{SourceText} · {EntryText} · {UpdatedText}";

    // UIA ids for the row's buttons (J2 I-12). The rows are re-created from the
    // core's list on every render, so the id never survives a stale container.
    public string ToggleAutomationId => $"ruleset-toggle-{Id}";

    public string RefreshAutomationId => $"ruleset-refresh-{Id}";

    public string EditBodyAutomationId => $"ruleset-edit-body-{Id}";

    public string RenameAutomationId => $"ruleset-rename-{Id}";

    public string DeleteAutomationId => $"ruleset-delete-{Id}";
}

/// <summary>
/// One of the six geo files `POST /ruleset/geo_assets` reports. A missing file
/// is a normal state (a fresh install has none) and is shown as 缺失, not as an
/// error.
/// </summary>
public sealed class GeoAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("exists")]
    public bool Exists { get; set; }

    /// <summary>The inverse of <see cref="Exists"/>, for the Loc.T("rs.geo.missingLabel") badge.</summary>
    public bool Missing => !Exists;

    [JsonPropertyName("bytes")]
    public double Bytes { get; set; }

    [JsonPropertyName("modified")]
    public double? Modified { get; set; }

    public string ExistsLabel => Exists ? Loc.T("rs.geo.ready") : Loc.T("rs.geo.missingLabel");

    public string SizeText => Exists ? FormatBytes(Bytes) : string.Empty;

    public string DetailText => Exists
        ? $"{Name} · {SizeText}" + (Modified is double ms
            ? $" · {DateTimeOffset.FromUnixTimeMilliseconds((long)ms).ToLocalTime():MM-dd HH:mm}"
            : string.Empty)
        : Name;

    internal static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.0} {units[unit]}";
    }
}

/// <summary>
/// What `POST /ruleset/update_geo_assets` reports: the downloader's own log
/// lines, how many files landed, and whether the running core needs a restart.
/// </summary>
public sealed class GeoUpdate
{
    [JsonPropertyName("lines")]
    public List<string> Lines { get; set; } = [];

    [JsonPropertyName("updated")]
    public int Updated { get; set; }

    [JsonPropertyName("restart_needed")]
    public bool RestartNeeded { get; set; }

    /// <summary>One sentence for the notice bar; the raw lines go to the log.</summary>
    public string Summary()
    {
        string head = Loc.F("rs.geo.updatedCount", Updated);
        if (RestartNeeded)
        {
            head += Loc.T("rs.geo.restartNote");
        }
        return Lines.Count == 0 ? head : $"{head} · {string.Join("；", Lines)}";
    }
}