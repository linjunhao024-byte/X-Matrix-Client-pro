using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /subscription/list_subscriptions`. Field names and the
/// quota fields mirror the Rust `Subscription`; display strings (interval,
/// updated-at, quota) are computed here so the XAML has no formatting in it.
///
/// This is a class, not a record, because a refresh can fail after the list is
/// already on screen: the row has to repaint with the core's sentence without
/// rebuilding the whole page.
///
/// Every field of the Rust struct is here, including the three string fields
/// the editor can change (`rename_prefix` / `include` / `exclude`). The upsert
/// channel replaces the whole row, so sending a partial object would silently
/// blank those three on the core side.
/// </summary>
public sealed class SubscriptionItem : INotifyPropertyChanged
{
    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _url = string.Empty;
    private string _renamePrefix = string.Empty;
    private string _include = string.Empty;
    private string _exclude = string.Empty;
    private bool _enabled;
    private int _nodeCount;
    private int _updateIntervalMinutes;
    private double? _updatedAtMs;
    private string? _lastError;
    private double? _trafficUsed;
    private double? _trafficTotal;
    private double? _expiresAtMs;
    private bool _isBusy;

    /// <summary>UIA reads a container's name from ToString() (see NodeItem).</summary>
    public override string ToString() => Name;

    [JsonPropertyName("id")]
    public string Id
    {
        get => _id;
        set => SetField(ref _id, value);
    }

    [JsonPropertyName("name")]
    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    [JsonPropertyName("url")]
    public string Url
    {
        get => _url;
        set => SetField(ref _url, value);
    }

    /// <summary>Prefix the core prepends once when importing node names; "" = leave names alone.</summary>
    [JsonPropertyName("rename_prefix")]
    public string RenamePrefix
    {
        get => _renamePrefix;
        set => SetField(ref _renamePrefix, value);
    }

    /// <summary>Rust regex: only node names matching it are imported; "" = no filter.</summary>
    [JsonPropertyName("include")]
    public string Include
    {
        get => _include;
        set => SetField(ref _include, value);
    }

    /// <summary>Rust regex: names matching it are dropped; "" = no filter. Wins over include.</summary>
    [JsonPropertyName("exclude")]
    public string Exclude
    {
        get => _exclude;
        set => SetField(ref _exclude, value);
    }

    [JsonPropertyName("enabled")]
    public bool Enabled
    {
        get => _enabled;
        set => SetField(ref _enabled, value);
    }

    [JsonPropertyName("node_count")]
    public int NodeCount
    {
        get => _nodeCount;
        set => SetField(ref _nodeCount, value);
    }

    [JsonPropertyName("update_interval_minutes")]
    public int UpdateIntervalMinutes
    {
        get => _updateIntervalMinutes;
        set => SetField(ref _updateIntervalMinutes, value);
    }

    [JsonPropertyName("updated_at_ms")]
    public double? UpdatedAtMs
    {
        get => _updatedAtMs;
        set => SetField(ref _updatedAtMs, value);
    }

    [JsonPropertyName("last_error")]
    public string? LastError
    {
        get => _lastError;
        set => SetField(ref _lastError, value);
    }

    [JsonPropertyName("traffic_used")]
    public double? TrafficUsed
    {
        get => _trafficUsed;
        set => SetField(ref _trafficUsed, value);
    }

    [JsonPropertyName("traffic_total")]
    public double? TrafficTotal
    {
        get => _trafficTotal;
        set => SetField(ref _trafficTotal, value);
    }

    [JsonPropertyName("expires_at_ms")]
    public double? ExpiresAtMs
    {
        get => _expiresAtMs;
        set => SetField(ref _expiresAtMs, value);
    }

    /// <summary>Set while this row's own update is in flight; not persisted.</summary>
    [JsonIgnore]
    public bool IsBusy
    {
        get => _isBusy;
        set => SetField(ref _isBusy, value);
    }

    public bool HasError => !string.IsNullOrEmpty(LastError);

    public bool IsHealthy => !HasError && UpdatedAtMs is not null;

    public bool IsNeverUpdated => !HasError && UpdatedAtMs is null;

    public bool ShowDisabledBadge => !Enabled;

    public bool CanUpdate => !IsBusy;

    /// <summary>UIA ids for the row's buttons; the task book requires `sub-&lt;verb&gt;-&lt;id&gt;`.</summary>
    public string EditAutomationId => $"sub-edit-{Id}";

    public string DeleteAutomationId => $"sub-delete-{Id}";

    public string RefreshAutomationId => $"sub-refresh-{Id}";

    public string ToggleAutomationId => $"sub-toggle-{Id}";

    /// <summary>The row's 停用/启用 button text; mirrors Enabled so one button can flip it.</summary>
    public string ToggleLabel => Enabled ? Loc.T("routing.disable") : Loc.T("sub.editor.enabled");

    public string UpdateLabel => IsBusy ? Loc.T("sub.state.updating") : Loc.T("sub.action.update");

    public string NodesText => Loc.F("tray.tooltipNodes", NodeCount);

    /// <summary>0 means "only when I ask" in the Rust model, not "every 0 minutes".</summary>
    public string IntervalText => UpdateIntervalMinutes <= 0
        ? Loc.T("sub.schedule.manual")
        : Loc.F("sub.schedule.every", HumanInterval(UpdateIntervalMinutes));

    /// <summary>Relative for the recent past (a stale absolute date would read as "old news").</summary>
    public string UpdatedText
    {
        get
        {
            if (UpdatedAtMs is not double milliseconds)
            {
                return Loc.T("sub.updated.neverLabel");
            }
            DateTimeOffset when = DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
            TimeSpan delta = DateTimeOffset.UtcNow - when;
            if (delta.TotalSeconds < 60)
            {
                return Loc.T("sub.updated.justNow");
            }
            if (delta.TotalMinutes < 60)
            {
                return Loc.F("sub.updated.minutesAgo", (int)delta.TotalMinutes);
            }
            if (delta.TotalHours < 24)
            {
                return Loc.F("sub.updated.hoursAgo", (int)delta.TotalHours);
            }
            if (delta.TotalDays < 30)
            {
                return Loc.F("sub.updated.daysAgo", (int)delta.TotalDays);
            }
            return when.ToLocalTime().ToString("yyyy-MM-dd");
        }
    }

    public string MetaText => $"{NodesText} · {IntervalText} · {UpdatedText}";

    /// <summary>The core's own failure sentence, shown in full instead of hidden in a tooltip.</summary>
    public string ErrorText => LastError ?? string.Empty;

    public string DisabledNoteText => Loc.T("sub.disabled.note");

    /// <summary>
    /// Quota and expiry, when the provider sent a `subscription-userinfo` header.
    /// Absent numbers are left out rather than rendered as 0: a provider that
    /// reported nothing must not look like a provider that reported zero.
    /// </summary>
    public string ExtraText
    {
        get
        {
            // No total means the provider told us nothing about the plan. The
            // core leaves `traffic_used` set when a header carried upload/download
            // but no usable total (a total of 0 is "unlimited" there), so a lone
            // used figure would read as a plan that reported no quota but counts
            // usage anyway — say the plain truth instead of inventing a "/ 共".
            if (TrafficTotal is not double total)
            {
                return Loc.T("sub.traffic.none");
            }
            var parts = new List<string>
            {
                Loc.F("sub.traffic.used", (TrafficUsed is double usedBytes ? FormatQuota(usedBytes) : Loc.T("settings.autostartUnknown")), FormatQuota(total)),
            };
            if (ExpiresAtMs is double expires)
            {
                parts.Add(Loc.F("sub.traffic.expires", DateTimeOffset.FromUnixTimeMilliseconds((long)expires).ToLocalTime().ToString("yyyy-MM-dd")));
            }
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Deep copy the list row for the editor, so cancelling changes nothing.</summary>
    public SubscriptionItem Clone()
    {
        var copy = new SubscriptionItem { Id = Id };
        copy.CopyFrom(this);
        return copy;
    }

    public void CopyFrom(SubscriptionItem other)
    {
        Name = other.Name;
        Url = other.Url;
        RenamePrefix = other.RenamePrefix;
        Include = other.Include;
        Exclude = other.Exclude;
        Enabled = other.Enabled;
        NodeCount = other.NodeCount;
        UpdateIntervalMinutes = other.UpdateIntervalMinutes;
        UpdatedAtMs = other.UpdatedAtMs;
        LastError = other.LastError;
        TrafficUsed = other.TrafficUsed;
        TrafficTotal = other.TrafficTotal;
        ExpiresAtMs = other.ExpiresAtMs;
    }

    /// <summary>
    /// The whole row as `upsert_subscription` wants it: every field, snake_case,
    /// with `id` passed through untouched. The core replaces the row wholesale,
    /// so this is the only shape that cannot drop `node_count` / quota / last_error.
    /// </summary>
    public Dictionary<string, object?> ToUpsertPayload() => new()
    {
        ["id"] = Id,
        ["name"] = Name,
        ["url"] = Url,
        ["rename_prefix"] = RenamePrefix,
        ["include"] = Include,
        ["exclude"] = Exclude,
        ["enabled"] = Enabled,
        ["update_interval_minutes"] = UpdateIntervalMinutes,
        ["updated_at_ms"] = UpdatedAtMs,
        ["node_count"] = NodeCount,
        ["last_error"] = LastError,
        ["traffic_used"] = TrafficUsed,
        ["traffic_total"] = TrafficTotal,
        ["expires_at_ms"] = ExpiresAtMs,
    };

    private static string HumanInterval(int minutes)
    {
        if (minutes % (24 * 60) == 0)
        {
            return Loc.F("time.durationDays", minutes / (24 * 60));
        }
        if (minutes % 60 == 0)
        {
            return Loc.F("time.durationHours", minutes / 60);
        }
        return Loc.F("time.durationMinutes", minutes);
    }

    /// <summary>Quota figures are read by humans in GB/MB; bytes are the wire unit.</summary>
    private static string FormatQuota(double bytes)
    {
        const double megabyte = 1024d * 1024d;
        const double gigabyte = megabyte * 1024d;
        if (bytes >= gigabyte)
        {
            return $"{bytes / gigabyte:0.##} GB";
        }
        if (bytes >= megabyte)
        {
            return $"{bytes / megabyte:0.#} MB";
        }
        if (bytes >= 1024d)
        {
            return $"{bytes / 1024d:0.#} KB";
        }
        return $"{bytes:0} B";
    }

    private static readonly string[] Computed =
    [
        nameof(HasError), nameof(IsHealthy), nameof(IsNeverUpdated),
        nameof(ShowDisabledBadge), nameof(CanUpdate), nameof(UpdateLabel),
        nameof(NodesText), nameof(IntervalText), nameof(UpdatedText), nameof(MetaText),
        nameof(ErrorText), nameof(ExtraText), nameof(EditAutomationId),
        nameof(DeleteAutomationId), nameof(RefreshAutomationId),
        nameof(ToggleAutomationId), nameof(ToggleLabel),
        nameof(DisabledNoteText),
    ];

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        OnPropertyChanged(property);
        foreach (string name in Computed)
        {
            OnPropertyChanged(name);
        }
        return true;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string? property)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>What `POST /subscription/refresh_subscription` reports for one source.</summary>
public sealed record RefreshOutcome(
    SubscriptionItem Subscription,
    int Imported,
    int Removed,
    int Filtered,
    List<string> Skipped,
    string? Note);