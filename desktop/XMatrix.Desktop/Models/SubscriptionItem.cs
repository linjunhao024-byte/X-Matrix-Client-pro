using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /subscription/list_subscriptions`. Field names and the
/// quota fields mirror the Rust `Subscription`; display strings (interval,
/// updated-at, quota) are computed here so the XAML has no formatting in it.
///
/// This is a class, not a record, because a refresh can fail after the list is
/// already on screen: the row has to repaint with the core's sentence without
/// rebuilding the whole page.
/// </summary>
public sealed class SubscriptionItem : INotifyPropertyChanged
{
    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _url = string.Empty;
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

    public string UpdateLabel => IsBusy ? "更新中…" : "更新";

    public string NodesText => $"{NodeCount} 个节点";

    /// <summary>0 means "only when I ask" in the Rust model, not "every 0 minutes".</summary>
    public string IntervalText => UpdateIntervalMinutes <= 0
        ? "仅手动更新"
        : $"每 {HumanInterval(UpdateIntervalMinutes)}";

    public string UpdatedText => UpdatedAtMs is double milliseconds
        ? $"更新于 {DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds).ToLocalTime():MM-dd HH:mm}"
        : "从未更新";

    public string MetaText => $"{NodesText} · {IntervalText} · {UpdatedText}";

    /// <summary>The core's own failure sentence, shown in full instead of hidden in a tooltip.</summary>
    public string ErrorText => LastError ?? string.Empty;

    public bool ShowExtra => ExtraText.Length > 0;

    /// <summary>Quota and expiry, when the provider sent a `subscription-userinfo` header.</summary>
    public string ExtraText
    {
        get
        {
            var parts = new List<string>();
            if (TrafficUsed is not null || TrafficTotal is not null)
            {
                string used = FormatBytes(TrafficUsed ?? 0);
                parts.Add(TrafficTotal is double total && total > 0
                    ? $"流量 {used} / {FormatBytes(total)}"
                    : $"流量 {used}");
            }
            if (ExpiresAtMs is double expires)
            {
                parts.Add($"到期 {DateTimeOffset.FromUnixTimeMilliseconds((long)expires).ToLocalTime():yyyy-MM-dd}");
            }
            return string.Join(" · ", parts);
        }
    }

    public void CopyFrom(SubscriptionItem other)
    {
        Name = other.Name;
        Url = other.Url;
        Enabled = other.Enabled;
        NodeCount = other.NodeCount;
        UpdateIntervalMinutes = other.UpdateIntervalMinutes;
        UpdatedAtMs = other.UpdatedAtMs;
        LastError = other.LastError;
        TrafficUsed = other.TrafficUsed;
        TrafficTotal = other.TrafficTotal;
        ExpiresAtMs = other.ExpiresAtMs;
    }

    private static string HumanInterval(int minutes)
    {
        if (minutes % (24 * 60) == 0)
        {
            return $"{minutes / (24 * 60)} 天";
        }
        if (minutes % 60 == 0)
        {
            return $"{minutes / 60} 小时";
        }
        return $"{minutes} 分钟";
    }

    private static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }

    private static readonly string[] Computed =
    [
        nameof(HasError), nameof(IsHealthy), nameof(IsNeverUpdated),
        nameof(ShowDisabledBadge), nameof(CanUpdate), nameof(UpdateLabel),
        nameof(NodesText), nameof(IntervalText), nameof(UpdatedText), nameof(MetaText),
        nameof(ErrorText), nameof(ShowExtra), nameof(ExtraText),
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