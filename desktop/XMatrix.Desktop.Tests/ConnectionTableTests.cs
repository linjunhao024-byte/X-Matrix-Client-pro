using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// The connections page's shell-side table: search, the four orders, the two
/// views and the CSV writer. The channel only reports a snapshot; everything a
/// user does to that snapshot is decided here, so the edge cases (null byte
/// counts, an unparseable timestamp, an empty host, a host with a comma) are
/// checked without a window or a core.
/// </summary>
public sealed class ConnectionTableTests
{
    private static ConnectionInfo Conn(
        string id,
        string host = "example.com",
        string process = "",
        string rule = "match",
        string network = "tcp",
        double? upload = null,
        double? download = null,
        string start = "2026-01-01T00:00:00Z",
        params string[] chains)
        => new()
        {
            Id = id,
            Host = host,
            Process = process,
            Rule = rule,
            Network = network,
            Upload = upload,
            Download = download,
            Start = start,
            Chains = [.. chains],
        };

    [Fact]
    public void Search_looks_at_host_process_rule_network_and_every_chain()
    {
        var rows = new[]
        {
            Conn("1", host: "Example.COM"),
            Conn("2", host: "two.example", process: @"C:\Program Files\Chrome\chrome.exe"),
            Conn("3", host: "three.example", rule: "proxy-github"),
            Conn("4", host: "four.example", network: "udp"),
            Conn("5", host: "five.example", chains: ["direct", "vps-tokyo"]),
        };

        Assert.Equal(["1"], ConnectionTable.Filter(rows, "example.com").Select(r => r.Id));
        Assert.Equal(["2"], ConnectionTable.Filter(rows, "chrome").Select(r => r.Id));
        Assert.Equal(["3"], ConnectionTable.Filter(rows, "GITHUB").Select(r => r.Id));
        Assert.Equal(["4"], ConnectionTable.Filter(rows, "UDP").Select(r => r.Id));
        Assert.Equal(["5"], ConnectionTable.Filter(rows, "tokyo").Select(r => r.Id));
        Assert.Equal(5, ConnectionTable.Filter(rows, "  ").Count);
        Assert.Empty(ConnectionTable.Filter(rows, "nothing-matches"));
    }

    [Fact]
    public void Start_order_is_newest_first_and_unparseable_times_go_last()
    {
        var rows = new[]
        {
            Conn("old", start: "2026-01-01T00:00:00Z"),
            Conn("bad", start: "not-a-time"),
            Conn("new", start: "2026-01-01T00:00:09Z"),
            Conn("mid", start: "2026-01-01T00:00:05Z"),
        };

        Assert.Equal(
            ["new", "mid", "old", "bad"],
            ConnectionTable.Sort(rows, ConnectionSort.Start).Select(r => r.Id));
    }

    [Fact]
    public void Download_and_upload_orders_put_the_largest_first_and_a_missing_count_at_zero()
    {
        var rows = new[]
        {
            Conn("small", upload: 10, download: 10),
            Conn("none", upload: null, download: null),
            Conn("big", upload: 900, download: 5_000),
        };

        Assert.Equal(
            ["big", "small", "none"],
            ConnectionTable.Sort(rows, ConnectionSort.Download).Select(r => r.Id));
        Assert.Equal(
            ["big", "small", "none"],
            ConnectionTable.Sort(rows, ConnectionSort.Upload).Select(r => r.Id));
    }

    [Fact]
    public void Host_order_ignores_case_and_puts_an_empty_host_before_letters()
    {
        var rows = new[]
        {
            Conn("b", host: "beta.example"),
            Conn("a", host: "Alpha.example"),
            Conn("blank", host: ""),
        };

        Assert.Equal(
            ["blank", "a", "b"],
            ConnectionTable.Sort(rows, ConnectionSort.Host).Select(r => r.Id));
    }

    [Fact]
    public void The_list_view_keeps_one_row_per_connection_with_the_kernel_id()
    {
        var rows = ConnectionTable.BuildRows([Conn("conn-7", upload: 1)], grouped: false, ConnectionSort.Start);

        ConnectionRow row = Assert.Single(rows);
        Assert.False(row.IsGroup);
        Assert.Equal("conn-7", row.Key);
        Assert.Equal("conn-row-conn-7", row.AutomationId);
        Assert.Equal("conn-7", row.CloseId);
        Assert.True(row.CanClose);
        Assert.Equal("conn-close-conn-7", row.CloseAutomationId);
        Assert.False(row.HasBadge);
    }

    [Fact]
    public void A_connection_without_an_id_still_gets_a_distinct_row_id()
    {
        var rows = ConnectionTable.BuildRows(
            [Conn(""), Conn("")],
            grouped: false,
            ConnectionSort.Start);

        Assert.Equal(["conn-row-anon-0", "conn-row-anon-1"], rows.Select(r => r.AutomationId));
        Assert.All(rows, row => Assert.Null(row.CloseId));
    }

    [Fact]
    public void The_grouped_view_makes_one_row_per_host_with_count_and_byte_sums()
    {
        var rows = ConnectionTable.BuildRows(
            [
                Conn("1", host: "Example.com", upload: 10, download: 1, start: "2026-01-01T00:00:01Z"),
                Conn("2", host: "example.com", upload: 20, download: null, start: "2026-01-01T00:00:03Z"),
                Conn("3", host: "other.example", upload: 5, download: 5),
            ],
            grouped: true,
            ConnectionSort.Download);

        Assert.Equal(2, rows.Count);
        // Download order is by the rolled-up sum, so other.example (5 B) leads.
        Assert.Equal("other.example", rows[0].HostText);
        ConnectionRow example = Assert.Single(rows, row => row.HostText == "Example.com");
        Assert.True(example.IsGroup);
        Assert.False(example.CanClose);
        Assert.Equal("conn-row-group-Example.com", example.AutomationId);
        Assert.Equal("2 条", example.BadgeText);
        Assert.True(example.HasBadge);
        Assert.Equal("↑ 30 B · ↓ 1 B", example.TrafficText);
        Assert.Contains("2 条连接", example.DetailText);
    }

    [Fact]
    public void Grouping_an_unreported_host_gives_a_stable_placeholder_row()
    {
        var rows = ConnectionTable.BuildRows(
            [Conn("1", host: ""), Conn("2", host: "  ")],
            grouped: true,
            ConnectionSort.Host);

        ConnectionRow row = Assert.Single(rows);
        Assert.Equal("（内核未报告）", row.HostText);
        Assert.Equal("conn-row-group-unknown", row.AutomationId);
    }

    [Fact]
    public void The_grouped_view_names_the_processes_behind_a_row()
    {
        var rows = ConnectionTable.BuildRows(
            [
                Conn("1", host: "example.com", process: @"C:\apps\chrome.exe"),
                Conn("2", host: "example.com", process: @"D:\apps\Code.exe"),
                Conn("3", host: "example.com", process: @"C:\apps\chrome.exe"),
            ],
            grouped: true,
            ConnectionSort.Host);

        ConnectionRow row = Assert.Single(rows);
        Assert.Equal("chrome.exe、Code.exe", row.ProcessText);
        Assert.True(row.HasProcess);
    }

    [Fact]
    public void Csv_has_the_documented_header_and_quotes_only_when_needed()
    {
        string csv = ConnectionTable.ToCsv(
        [
            Conn(
                "1",
                host: "a,b",
                rule: "say \"hi\"",
                upload: 1.5,
                download: null,
                start: "2026-01-01T00:00:00Z",
                chains: ["n1", "n2"]),
        ]);

        string[] lines = csv.Split('\n');
        Assert.Equal(ConnectionTable.CsvHeader, lines[0]);
        Assert.Equal(
            "\"a,b\",tcp,\"say \"\"hi\"\"\",n1 > n2,1.5,,2026-01-01T00:00:00Z",
            lines[1]);
        Assert.Equal(string.Empty, lines[2]);
        Assert.EndsWith("\n", csv);
    }

    [Fact]
    public void Csv_of_nothing_is_the_header_alone()
    {
        Assert.Equal(ConnectionTable.CsvHeader + "\n", ConnectionTable.ToCsv([]));
    }

    [Theory]
    [InlineData("example.com", "group-example.com")]
    [InlineData("  example.com  ", "group-example.com")]
    [InlineData("two words", "group-two_words")]
    [InlineData("", "group-unknown")]
    [InlineData(null, "group-unknown")]
    public void Group_key_stays_readable_and_safe_for_an_automation_id(string? host, string expected)
    {
        Assert.Equal(expected, ConnectionTable.GroupKey(host));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Chrome\chrome.exe", "chrome.exe")]
    [InlineData("/usr/bin/curl", "curl")]
    [InlineData("chrome.exe", "chrome.exe")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Process_base_name_drops_the_directory(string? path, string expected)
    {
        Assert.Equal(expected, ConnectionTable.ProcessBaseName(path));
    }
}