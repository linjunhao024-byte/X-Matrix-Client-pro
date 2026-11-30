using System.Globalization;
using System.Text;
using XMatrix.Desktop.Models;

namespace XMatrix.Desktop.Services;

/// <summary>How the connections table is ordered. Start is newest-first, the others largest-first.</summary>
public enum ConnectionSort
{
    Start = 0,
    Download = 1,
    Upload = 2,
    Host = 3,
}

/// <summary>
/// The pure half of the connections page: search, sort, the two views and the
/// CSV export. None of it touches a control or the core, so the tricky parts —
/// a missing byte count, a start time the kernel wrote in an unexpected shape,
/// an empty host, a host with a comma in it — can be unit-tested without
/// launching the shell.
///
/// Semantics follow the old Vue page: search looks at host, process, rule,
/// network and every chain (the task asks for host/process/rule; the extra two
/// were already searchable and dropping them would be a regression), and a
/// blank needle means everything.
/// </summary>
public static class ConnectionTable
{
    /// <summary>CSV column order, kept identical to the old shell's export.</summary>
    public const string CsvHeader = "host,network,rule,chains,upload,download,start";

    /// <summary>Case-insensitive substring search across the fields a user can see.</summary>
    public static IReadOnlyList<ConnectionInfo> Filter(IEnumerable<ConnectionInfo> source, string? query)
    {
        var rows = source.ToList();
        string needle = query?.Trim() ?? string.Empty;
        if (needle.Length == 0)
        {
            return rows;
        }

        return rows.Where(row => Matches(row, needle)).ToList();
    }

    /// <summary>Filter first, then order. Missing byte counts count as zero, never as "largest".</summary>
    public static IReadOnlyList<ConnectionInfo> Visible(
        IEnumerable<ConnectionInfo> source,
        string? query,
        ConnectionSort sort)
        => Sort(Filter(source, query), sort);

    public static IReadOnlyList<ConnectionInfo> Sort(IEnumerable<ConnectionInfo> source, ConnectionSort sort)
    {
        var rows = source.ToList();
        IEnumerable<ConnectionInfo> ordered = sort switch
        {
            ConnectionSort.Download => rows
                .OrderByDescending(row => Bytes(row.Download))
                .ThenByDescending(row => StartTicks(row.Start))
                .ThenBy(row => row.Id, StringComparer.Ordinal),
            ConnectionSort.Upload => rows
                .OrderByDescending(row => Bytes(row.Upload))
                .ThenByDescending(row => StartTicks(row.Start))
                .ThenBy(row => row.Id, StringComparer.Ordinal),
            ConnectionSort.Host => rows
                .OrderBy(row => row.Host ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(row => StartTicks(row.Start))
                .ThenBy(row => row.Id, StringComparer.Ordinal),
            _ => rows
                .OrderByDescending(row => StartTicks(row.Start))
                .ThenByDescending(row => Bytes(row.Download))
                .ThenBy(row => row.Id, StringComparer.Ordinal),
        };
        return ordered.ToList();
    }

    /// <summary>
    /// Turn the filtered sample into rows for whichever view is selected.
    /// Individual rows keep the kernel id; grouped rows roll up count, bytes,
    /// the newest start time and the (up to three) owning process names.
    /// </summary>
    public static IReadOnlyList<ConnectionRow> BuildRows(
        IReadOnlyList<ConnectionInfo> filtered,
        bool grouped,
        ConnectionSort sort)
    {
        if (!grouped)
        {
            var rows = new List<ConnectionRow>(filtered.Count);
            for (int index = 0; index < filtered.Count; index++)
            {
                rows.Add(ConnectionRow.ForConnection(filtered[index], index));
            }
            return rows;
        }

        var groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        foreach (ConnectionInfo info in filtered)
        {
            string hostKey = (info.Host ?? string.Empty).Trim();
            if (!groups.TryGetValue(hostKey, out Group? group))
            {
                group = new Group(hostKey);
                groups[hostKey] = group;
            }
            group.Add(info);
        }

        IEnumerable<Group> ordered = sort switch
        {
            ConnectionSort.Upload => groups.Values
                .OrderByDescending(group => group.Upload)
                .ThenByDescending(group => group.Count)
                .ThenBy(group => group.Host, StringComparer.OrdinalIgnoreCase),
            ConnectionSort.Download => groups.Values
                .OrderByDescending(group => group.Download)
                .ThenByDescending(group => group.Count)
                .ThenBy(group => group.Host, StringComparer.OrdinalIgnoreCase),
            ConnectionSort.Host => groups.Values
                .OrderBy(group => group.Host, StringComparer.OrdinalIgnoreCase),
            _ => groups.Values
                .OrderByDescending(group => group.NewestTicks)
                .ThenByDescending(group => group.Count)
                .ThenBy(group => group.Host, StringComparer.OrdinalIgnoreCase),
        };

        var groupedRows = new List<ConnectionRow>(groups.Count);
        foreach (Group group in ordered)
        {
            groupedRows.Add(ConnectionRow.ForGroup(
                group.Host,
                group.Count,
                group.Upload,
                group.Download,
                group.NewestStartText,
                group.ProcessNames()));
        }
        return groupedRows;
    }

    /// <summary>
    /// Render visible connections as RFC 4180 CSV, header first, trailing
    /// newline last. A field is quoted only when a spreadsheet would otherwise
    /// misread it (comma, quote, CR, LF); a missing byte count is an empty
    /// cell, not the text "null".
    /// </summary>
    public static string ToCsv(IEnumerable<ConnectionInfo> rows)
    {
        var builder = new StringBuilder();
        builder.Append(CsvHeader).Append('\n');
        foreach (ConnectionInfo row in rows)
        {
            builder
                .Append(Field(row.Host)).Append(',')
                .Append(Field(row.Network)).Append(',')
                .Append(Field(row.Rule)).Append(',')
                .Append(Field(string.Join(" > ", row.Chains))).Append(',')
                .Append(Number(row.Upload)).Append(',')
                .Append(Number(row.Download)).Append(',')
                .Append(Field(row.Start)).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>
    /// Primary key for a grouped row. Host names are user-visible, so the key
    /// keeps them readable (conn-row-group-example.com) while replacing
    /// whitespace/control characters that would make a UIA id unusable.
    /// </summary>
    public static string GroupKey(string? host)
    {
        string trimmed = (host ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "group-unknown";
        }
        var builder = new StringBuilder("group-");
        foreach (char ch in trimmed)
        {
            builder.Append(char.IsWhiteSpace(ch) || char.IsControl(ch) ? '_' : ch);
        }
        return builder.ToString();
    }

    /// <summary>Last path segment of a kernel-reported process path, or "".</summary>
    public static string ProcessBaseName(string? path)
    {
        string value = path?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return string.Empty;
        }
        int cut = value.LastIndexOfAny(['\\', '/']);
        string name = cut >= 0 ? value[(cut + 1)..] : value;
        return name.Trim();
    }

    private static bool Matches(ConnectionInfo row, string needle)
    {
        return TextContains(row.Host, needle)
            || TextContains(row.Process, needle)
            || TextContains(row.Rule, needle)
            || TextContains(row.Network, needle)
            || row.Chains.Any(chain => TextContains(chain, needle));
    }

    private static bool TextContains(string? value, string needle)
        => !string.IsNullOrEmpty(value) && value.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static double Bytes(double? value)
        => value is { } number && !double.IsNaN(number) && number > 0 ? number : 0;

    /// <summary>RFC3339-ish start time as UTC ticks; unparseable sorts last on "newest first".</summary>
    private static long StartTicks(string? start)
    {
        if (DateTimeOffset.TryParse(
                start,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset parsed))
        {
            return parsed.UtcTicks;
        }
        return long.MinValue;
    }

    private static string Field(string? value)
    {
        string text = value ?? string.Empty;
        if (text.IndexOfAny([',', '"', '\n', '\r']) < 0)
        {
            return text;
        }
        return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static string Number(double? value)
    {
        if (value is not { } number || double.IsNaN(number) || double.IsInfinity(number))
        {
            return string.Empty;
        }
        return number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Roll-up bucket for one host while the grouped view is built.</summary>
    private sealed class Group(string host)
    {
        private readonly List<string> _processes = [];
        private readonly HashSet<string> _processKeys = new(StringComparer.OrdinalIgnoreCase);

        public string Host { get; } = host;

        public int Count { get; private set; }

        public double Upload { get; private set; }

        public double Download { get; private set; }

        public long NewestTicks { get; private set; } = long.MinValue;

        public string NewestStartText { get; private set; } = "—";

        public void Add(ConnectionInfo info)
        {
            Count++;
            Upload += Bytes(info.Upload);
            Download += Bytes(info.Download);
            long ticks = StartTicks(info.Start);
            if (ticks >= NewestTicks)
            {
                NewestTicks = ticks;
                NewestStartText = info.StartText;
            }
            string process = ProcessBaseName(info.Process);
            if (process.Length > 0 && _processKeys.Add(process))
            {
                _processes.Add(process);
            }
        }

        public IReadOnlyList<string> ProcessNames() => _processes;
    }
}