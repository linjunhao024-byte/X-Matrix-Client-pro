using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S12: the About page's diagnostics package. The two load-bearing promises —
/// the manifest is exactly the eight documented entries, and no credential marker
/// reaches any byte of the zip — are checked against seeded content, because the
/// real core cannot be started in a unit test (and must not be started on this
/// machine at all).
/// </summary>
public sealed class DiagnosticsPackageTests
{
    private static readonly Regex Forbidden =
        new("password|uuid|pbk", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string DefaultSettings = """
        {
          "webdav_url": "https://dav.example/dav",
          "webdav_username": "alice",
          "dns_servers": "9.9.9.9",
          "mode": "rule"
        }
        """;

    private static DiagnosticsSnapshot Snapshot(
        string? settings = null,
        IReadOnlyList<DiagnosticsNode>? nodes = null,
        string? xray = null,
        string? singBox = null,
        string? coreOut = null,
        string? shell = null)
        => new(
            AppInfoJson: """{"name":"X-Matrix","version":"0.1.0","platform":"windows","arch":"x64"}""",
            UpdateCurrent: "0.1.0",
            UpdateLatest: "0.2.0",
            HasUpdate: true,
            CheckUpdateError: null,
            SettingsJson: settings ?? DefaultSettings,
            Nodes: nodes ?? [],
            XrayLog: xray,
            SingBoxLog: singBox,
            CoreOutLog: coreOut,
            ShellLog: shell,
            ExportedAt: new DateTimeOffset(2026, 11, 30, 20, 15, 0, TimeSpan.FromHours(8)));

    [Fact]
    public void The_manifest_is_the_eight_documented_entries_in_order()
    {
        Assert.Equal(
            [
                "version.txt",
                "settings.json",
                "nodes.txt",
                "logs/xray.log",
                "logs/sing-box.log",
                "logs/core.out.log",
                "shell.log",
                "README.txt",
            ],
            DiagnosticsPackage.EntryNames);
    }

    [Fact]
    public void Build_produces_exactly_the_manifest_entries()
    {
        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot());

        Assert.Equal(8, entries.Count);
        Assert.Equal(DiagnosticsPackage.EntryNames.OrderBy(n => n, StringComparer.Ordinal),
            entries.Keys.OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Settings_keep_the_documented_values_and_drop_credential_fields()
    {
        const string seeded = """
            {
              "webdav_url": "https://dav.example/dav",
              "webdav_username": "alice",
              "webdav_password": "hunter2",
              "dns_servers": "9.9.9.9",
              "uuid": "4f9d0f6f-0000-0000-0000-000000000000",
              "pbk": "abcdef",
              "private_key": "-----BEGIN-----",
              "subscription_url": "https://panel.example/sub?uuid=abc"
            }
            """;

        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(settings: seeded));
        JsonObject settings = JsonNode.Parse(entries[DiagnosticsPackage.SettingsFile])!.AsObject();

        Assert.Null(settings["webdav_password"]);
        Assert.Null(settings["uuid"]);
        Assert.Null(settings["pbk"]);
        Assert.Null(settings["private_key"]);
        Assert.Equal("https://dav.example/dav", (string?)settings["webdav_url"]);
        Assert.Equal("alice", (string?)settings["webdav_username"]);
        Assert.Equal("9.9.9.9", (string?)settings["dns_servers"]);
        // Not on the verbatim list, so a token in a query string is scrubbed too.
        Assert.Equal("https://panel.example/sub?***=abc", (string?)settings["subscription_url"]);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void A_webdav_password_nested_in_an_array_is_dropped_too()
    {
        const string seeded = """
            {"profiles":[{"name":"work","webdav_password":"hunter2"},{"name":"home"}]}
            """;

        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(settings: seeded));
        string text = entries[DiagnosticsPackage.SettingsFile];

        Assert.DoesNotContain("hunter2", text);
        Assert.Contains("\"name\": \"home\"", text);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void Log_lines_are_scrubbed_before_they_enter_the_package()
    {
        const string xray = """
            first line
            password=secret loader failed
            node UUID 4f9d0f6f-0000-0000-0000-000000000000 rejected
            PBKDF2 iterations are too high
            last line
            """;

        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(xray: xray));
        string text = entries[DiagnosticsPackage.XrayLogFile];

        Assert.Contains("first line", text);
        Assert.Contains("last line", text);
        Assert.Contains("***", text);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void Only_the_last_two_hundred_log_lines_are_kept()
    {
        string log = string.Join('\n', Enumerable.Range(0, 250).Select(i => $"line-{i}")) + "\n";

        string tail = DiagnosticsPackage.Tail(log);
        string[] lines = tail.TrimEnd('\n').Split('\n');

        Assert.Equal(DiagnosticsPackage.LogLines, lines.Length);
        Assert.Equal("line-50", lines[0]);
        Assert.Equal("line-249", lines[^1]);
    }

    [Fact]
    public void A_long_log_line_is_cut_to_exactly_five_hundred_characters()
    {
        string tail = DiagnosticsPackage.Tail(new string('x', 600));

        Assert.Equal(DiagnosticsPackage.LogLineChars, tail.TrimEnd('\n').Length);
        Assert.Equal(500, tail.TrimEnd('\n').Length);
    }

    [Fact]
    public void A_missing_log_becomes_the_one_sentence_marker()
    {
        Assert.Equal(
            DiagnosticsPackage.MissingMarker + "\n",
            DiagnosticsPackage.Tail(null));
    }

    [Fact]
    public void A_present_but_empty_log_stays_empty()
    {
        Assert.Equal(string.Empty, DiagnosticsPackage.Tail(string.Empty));
    }

    [Fact]
    public void Windows_line_endings_are_normalised()
    {
        Assert.Equal("a\nb\n", DiagnosticsPackage.Tail("a\r\nb\r\n"));
        Assert.Equal("a\nb\n", DiagnosticsPackage.Tail("a\rb\r"));
    }

    [Fact]
    public void Nodes_txt_is_one_tab_separated_line_per_node()
    {
        DiagnosticsNode[] nodes =
        [
            new("节点一", "Vless", "1.2.3.4", 443),
            new("uuid-node", "Trojan", "example.com", 8443),
        ];

        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(nodes: nodes));
        string[] lines = entries[DiagnosticsPackage.NodesFile].TrimEnd('\n').Split('\n');

        Assert.Equal(2, lines.Length);
        Assert.Equal("节点一\tVless\t1.2.3.4:443", lines[0]);
        Assert.Equal("***-node\tTrojan\texample.com:8443", lines[1]);
        Assert.DoesNotContain("4f9d0f6f", lines[1]);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void An_empty_node_list_says_so_instead_of_writing_an_empty_file()
    {
        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(nodes: []));

        Assert.Equal("当前配置里还没有节点。\n", entries[DiagnosticsPackage.NodesFile]);
    }

    [Fact]
    public void Version_txt_has_the_core_json_the_update_answer_and_a_local_export_time()
    {
        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot());
        JsonObject root = JsonNode.Parse(entries[DiagnosticsPackage.VersionFile])!.AsObject();

        Assert.Equal("2026-11-30T20:15:00+08:00", (string?)root["exported_at"]);
        Assert.Equal("0.1.0", (string?)root["app_info"]?["version"]);
        Assert.Equal("0.1.0", (string?)root["check_update"]?["current"]);
        Assert.Equal("0.2.0", (string?)root["check_update"]?["latest"]);
        Assert.True((bool?)root["check_update"]?["has_update"]);
        Assert.Null(root["check_update"]?["error"]);
    }

    [Fact]
    public void A_failed_update_check_is_recorded_and_scrubbed_not_hidden()
    {
        DiagnosticsSnapshot snapshot = Snapshot() with
        {
            HasUpdate = null,
            CheckUpdateError = "system/check_update 失败：token password=abc",
        };

        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(snapshot);
        JsonObject root = JsonNode.Parse(entries[DiagnosticsPackage.VersionFile])!.AsObject();

        Assert.Null(root["check_update"]?["has_update"]);
        Assert.Equal("system/check_update 失败：token ***=abc", (string?)root["check_update"]?["error"]);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void Readme_names_every_source_without_quoting_a_credential_marker()
    {
        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot());
        string readme = entries[DiagnosticsPackage.ReadmeFile];

        Assert.Contains("version.txt", readme);
        Assert.Contains("settings.json", readme);
        Assert.Contains("nodes.txt", readme);
        Assert.Contains("logs/xray.log", readme);
        Assert.Contains("logs/sing-box.log", readme);
        Assert.Contains("logs/core.out.log", readme);
        Assert.Contains("shell.log", readme);
        AssertNoForbiddenMarker(entries);
    }

    [Fact]
    public void Write_zip_round_trips_every_entry_and_declares_utf8_names()
    {
        IReadOnlyDictionary<string, string> entries = DiagnosticsPackage.Build(Snapshot(
            nodes: [new DiagnosticsNode("东京 · 节点", "Vless", "1.2.3.4", 443)],
            xray: "password=secret\nline two",
            shell: "壳的日志"));
        // Written next to the test binary rather than under %TEMP%: the runner's
        // temp directory is not reliably writable in every environment, and this
        // test only needs a real file so the zip round-trip is a file round-trip.
        string path = Path.Combine(
            AppContext.BaseDirectory,
            $"p4s12-{Guid.NewGuid():N}.zip");

        try
        {
            DiagnosticsPackage.WriteZip(path, entries);

            using ZipArchive archive = ZipFile.OpenRead(path);
            Assert.Equal(
                DiagnosticsPackage.EntryNames,
                archive.Entries.Select(entry => entry.FullName));
            foreach (string name in DiagnosticsPackage.EntryNames)
            {
                using var reader = new StreamReader(
                    archive.GetEntry(name)!.Open(),
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: true);
                Assert.Equal(entries[name], reader.ReadToEnd());
            }

            using var stream = File.OpenRead(path);
            Assert.True(stream.Length > 0);
            AssertNoForbiddenMarker(entries);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void AssertNoForbiddenMarker(IReadOnlyDictionary<string, string> entries)
    {
        foreach ((string name, string text) in entries)
        {
            Assert.False(
                Forbidden.IsMatch(name),
                $"entry name {name} carries a credential marker");
            Assert.False(
                Forbidden.IsMatch(text),
                $"entry {name} carries a credential marker");
        }
    }
}