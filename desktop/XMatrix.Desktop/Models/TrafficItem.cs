using System.Globalization;
using System.Text.Json.Serialization;

namespace XMatrix.Desktop.Models;

/// <summary>One live connection from the kernel's connection table.</summary>
public sealed class ConnectionInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("network")]
    public string Network { get; set; } = string.Empty;

    [JsonPropertyName("rule")]
    public string Rule { get; set; } = string.Empty;

    [JsonPropertyName("chains")]
    public List<string> Chains { get; set; } = [];

    /// <summary>Bytes uploaded on this connection; null when the kernel did not say.</summary>
    [JsonPropertyName("upload")]
    public double? Upload { get; set; }

    [JsonPropertyName("download")]
    public double? Download { get; set; }

    /// <summary>RFC3339 start time as reported by the kernel.</summary>
    [JsonPropertyName("start")]
    public string Start { get; set; } = string.Empty;

    [JsonPropertyName("process")]
    public string Process { get; set; } = string.Empty;

    public string HostText => string.IsNullOrEmpty(Host) ? "—" : Host;

    public string NetworkText => string.IsNullOrEmpty(Network) ? "—" : Network;

    public string ChainsText => Chains.Count == 0 ? "—" : string.Join(" › ", Chains);

    public string RuleText => string.IsNullOrEmpty(Rule) ? "—" : Rule;

    /// <summary>The kernel reports cumulative bytes per connection; show both.</summary>
    public string TrafficText => $"↑ {ByteText.Format(Upload)} · ↓ {ByteText.Format(Download)}";

    public string ProcessText => string.IsNullOrEmpty(Process) ? string.Empty : Process;

    public bool HasProcess => !string.IsNullOrEmpty(Process);

    public string StartText => ByteText.FormatClock(Start);
}

/// <summary>
/// `POST /engine/traffic_sample`. The counters are cumulative totals, not a
/// rate; the page subtracts two samples over wall time to show a rate.
/// `connections` is empty on Xray (no connection-list API) and
/// `supports_connections` says which case it is.
/// </summary>
public sealed class TrafficSample
{
    [JsonPropertyName("up_total")]
    public double? UpTotal { get; set; }

    [JsonPropertyName("down_total")]
    public double? DownTotal { get; set; }

    [JsonPropertyName("direct_up")]
    public double? DirectUp { get; set; }

    [JsonPropertyName("direct_down")]
    public double? DirectDown { get; set; }

    [JsonPropertyName("connections")]
    public List<ConnectionInfo> Connections { get; set; } = [];

    [JsonPropertyName("supports_connections")]
    public bool SupportsConnections { get; set; }
}

/// <summary>One minute of proxied traffic (`POST /engine/traffic_history`).</summary>
public sealed class TrafficPoint
{
    /// <summary>Unix minutes; null when the core could not place the point.</summary>
    [JsonPropertyName("minute")]
    public double? Minute { get; set; }

    [JsonPropertyName("up")]
    public double? Up { get; set; }

    [JsonPropertyName("down")]
    public double? Down { get; set; }

    public string TotalText => $"↑ {ByteText.Format(Up)} · ↓ {ByteText.Format(Down)}";

    public string MinuteText => ByteText.FormatMinute(Minute);
}

/// <summary>One page of a kernel log: the bytes after the caller's cursor.</summary>
public sealed class LogDelta
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    /// <summary>Total file size in bytes — the cursor for the next delta call.</summary>
    [JsonPropertyName("size")]
    public double? Size { get; set; }

    /// <summary>The file got shorter than the cursor, so the view must start over.</summary>
    [JsonPropertyName("reset")]
    public bool Reset { get; set; }
}

/// <summary>Formats byte counts and timestamps for the connection/traffic pages.</summary>
public static class ByteText
{
    private static readonly string[] Units = ["B", "KiB", "MiB", "GiB", "TiB"];

    /// <summary>Null (kernel gave no number) is "—", never a fake "0 B".</summary>
    public static string Format(double? bytes)
    {
        if (bytes is not { } value || double.IsNaN(value) || value < 0)
        {
            return "—";
        }
        double size = value;
        int unit = 0;
        while (size >= 1024 && unit < Units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return unit == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{size:0} {Units[unit]}")
            : string.Create(CultureInfo.InvariantCulture, $"{size:0.0} {Units[unit]}");
    }

    /// <summary>RFC3339 → "HH:mm:ss" local; anything unparseable falls back to a dash.</summary>
    public static string FormatClock(string rfc3339)
    {
        if (DateTimeOffset.TryParse(rfc3339, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }
        return "—";
    }

    /// <summary>Unix minutes → "MM-dd HH:mm".</summary>
    public static string FormatMinute(double? minute)
    {
        if (minute is not { } value || value <= 0)
        {
            return "—";
        }
        var stamp = DateTimeOffset.FromUnixTimeSeconds((long)(value * 60)).ToLocalTime();
        return stamp.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
