using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /process/list_processes`: an executable name and every pid
/// the core grouped under it (`{"name":"chrome.exe","pids":[1204,3310]}`).
/// </summary>
public sealed class ProcessInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("pids")]
    public List<int> Pids { get; set; } = [];

    /// <summary>
    /// Pids grouped under this name. A malformed answer with `"pids": null` must
    /// not crash the picker, so the count treats a missing list as zero.
    /// </summary>
    public int PidCount => Pids?.Count ?? 0;

    /// <summary>UIA reads a container's name from ToString() (see NodeItem).</summary>
    public override string ToString() => Name;
}

/// <summary>
/// One clickable row of the process picker. Its UIA id is the row's ordinal, not
/// a constant: duplicate AutomationIds inside an ItemsControl collapse to one
/// element in the UIA tree (J2 I-12), so each of the up-to-200 rows carries its
/// own number.
/// </summary>
public sealed class ProcessOption
{
    public required int Ordinal { get; init; }

    public required string Name { get; init; }

    public required int PidCount { get; init; }

    /// <summary>`chrome.exe · 3 个进程`, the sentence the row literally shows.</summary>
    public string RowText => Loc.F("process.rowSummary", Name, PidCount);

    public string AutomationId => $"process-row-{Ordinal}";

    public override string ToString() => RowText;
}

/// <summary>What the picker shows after one local filter pass.</summary>
public sealed record ProcessFilterResult(IReadOnlyList<ProcessOption> Rows, int Total);

/// <summary>
/// The picker's pure logic: case-insensitive substring match on the exe name,
/// capped at <see cref="MaxRows"/>, with the true match count kept so the
/// dialog can say it is showing a prefix rather than pretending that is all.
/// </summary>
public static class RoutingProcesses
{
    public const int MaxRows = 200;

    public static ProcessFilterResult Filter(IReadOnlyList<ProcessInfo> processes, string? query)
    {
        string needle = (query ?? string.Empty).Trim();
        var rows = new List<ProcessOption>(Math.Min(processes.Count, MaxRows));
        int total = 0;
        foreach (var process in processes)
        {
            if (needle.Length > 0
                && process.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }
            total++;
            if (rows.Count >= MaxRows)
            {
                // Keep counting: "只显示前 200 个" is a lie unless the number
                // after it is the real match count.
                continue;
            }
            rows.Add(new ProcessOption
            {
                Ordinal = rows.Count + 1,
                Name = process.Name,
                PidCount = process.PidCount,
            });
        }
        return new ProcessFilterResult(rows, total);
    }
}