using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of the connections table, in either view.
///
/// The row deliberately exposes strings rather than the raw
/// <see cref="ConnectionInfo"/>: "all connections" and "one row per host" are
/// two readings of the same sample, and the template should not care which one
/// it is painting. Every row that represents a kernel object derives its UIA id
/// from that object's primary key (I-12): a constant id on a template collapses
/// all realized rows into one automation element. A grouped row has no kernel
/// id, so it uses <c>group-&lt;host&gt;</c>.
/// </summary>
public sealed class ConnectionRow
{
    private ConnectionRow()
    {
    }

    /// <summary>Primary key with the view prefix already applied (id, or group-host).</summary>
    public string Key { get; private init; } = string.Empty;

    public string AutomationId => $"conn-row-{Key}";

    /// <summary>Readable name for UIA clients that report a row by name.</summary>
    public string AutomationName { get; private init; } = string.Empty;

    public bool IsGroup { get; private init; }

    public string HostText { get; private init; } = "—";

    /// <summary>"7 条" on a grouped row; empty on an individual row.</summary>
    public string BadgeText { get; private init; } = string.Empty;

    public bool HasBadge => BadgeText.Length > 0;

    public string TrafficText { get; private init; } = string.Empty;

    public string DetailText { get; private init; } = string.Empty;

    public string ProcessText { get; private init; } = string.Empty;

    public bool HasProcess => ProcessText.Length > 0;

    /// <summary>The kernel id to close, or null when the row cannot be closed.</summary>
    public string? CloseId { get; private init; }

    public bool CanClose => CloseId is not null;

    public string CloseAutomationId => CloseId is null ? string.Empty : $"conn-close-{Key}";

    public static ConnectionRow ForConnection(ConnectionInfo info, int index)
    {
        string key = string.IsNullOrWhiteSpace(info.Id) ? $"anon-{index}" : info.Id;
        return new ConnectionRow
        {
            Key = key,
            AutomationName = $"{info.HostText} {info.TrafficText}",
            IsGroup = false,
            HostText = info.HostText,
            TrafficText = info.TrafficText,
            DetailText = Loc.F("conn.row.chips", info.NetworkText, info.RuleText, info.ChainsText, info.StartText),
            ProcessText = info.ProcessText,
            // A row with no kernel id cannot be closed: "" is not an id, and
            // posting it back would close nothing while looking like it did.
            CloseId = string.IsNullOrWhiteSpace(info.Id) ? null : info.Id,
        };
    }

    public static ConnectionRow ForGroup(
        string host,
        int count,
        double upload,
        double download,
        string startText,
        IReadOnlyList<string> processes)
    {
        string displayHost = string.IsNullOrWhiteSpace(host) ? Loc.T("conn.group.unknown") : host;
        string processText = processes.Count switch
        {
            0 => string.Empty,
            1 => processes[0],
            <= 3 => string.Join("、", processes),
            _ => string.Join("、", processes.Take(3)) + Loc.F("conn.row.processesMore", processes.Count),
        };
        return new ConnectionRow
        {
            Key = ConnectionTable.GroupKey(host),
            AutomationName = Loc.F("conn.row.countPair", displayHost, count),
            IsGroup = true,
            HostText = displayHost,
            BadgeText = Loc.F("rs.entryCount", count),
            TrafficText = $"↑ {ByteText.Format(upload)} · ↓ {ByteText.Format(download)}",
            DetailText = Loc.F("conn.row.countSince", count, startText),
            ProcessText = processText,
            CloseId = null,
        };
    }

    public override string ToString() => AutomationName;
}