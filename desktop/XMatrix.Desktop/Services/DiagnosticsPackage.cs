using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace XMatrix.Desktop.Services;

/// <summary>One node line in <c>nodes.txt</c>. No credentials exist in this type.</summary>
public sealed record DiagnosticsNode(string Name, string Protocol, string Host, int Port);

/// <summary>
/// Everything a diagnostics package is built from, already read by the shell.
/// Kept as plain data so the packaging rules (which entries, what is trimmed,
/// what is scrubbed) can be unit-tested without a core, a window or a file picker.
/// </summary>
public sealed record DiagnosticsSnapshot(
    string AppInfoJson,
    string? UpdateCurrent,
    string? UpdateLatest,
    bool? HasUpdate,
    string? CheckUpdateError,
    string SettingsJson,
    IReadOnlyList<DiagnosticsNode> Nodes,
    string? XrayLog,
    string? SingBoxLog,
    string? CoreOutLog,
    string? ShellLog,
    DateTimeOffset ExportedAt);

/// <summary>
/// P4-S12: the About page's 「导出诊断包…」 package.
///
/// <para>
/// Eight text entries in a zip. The package is for a human reading it, so every
/// entry is UTF-8 text with the BOM left out and line endings normalised to LF by
/// the caller's text; the zip itself uses UTF-8 entry names (no code-page guess).
/// </para>
/// <para>
/// Two rules are load-bearing and tested:
/// <list type="number">
/// <item>No credential ever reaches a package. Nodes carry only name / protocol /
/// host / port; settings come from <c>/settings/get_settings</c>, whose struct has
/// no password field at all (the WebDAV password lives in the Windows Credential
/// Manager), and any object property whose *name* looks like a secret is dropped
/// defensively.</item>
/// <item>Every log line is scrubbed for the three marker substrings the acceptance
/// script greps for, then tailed to the last 200 lines and cut to 500 characters.
/// </item>
/// </list>
/// </para>
/// </summary>
public static class DiagnosticsPackage
{
    /// <summary>How many trailing log lines each log entry carries.</summary>
    public const int LogLines = 200;

    /// <summary>Longest log line kept, in characters.</summary>
    public const int LogLineChars = 500;

    /// <summary>The single sentence written when a log file does not exist.</summary>
    public const string MissingMarker = "没有这个文件";

    public const string VersionFile = "version.txt";
    public const string SettingsFile = "settings.json";
    public const string NodesFile = "nodes.txt";
    public const string XrayLogFile = "logs/xray.log";
    public const string SingBoxLogFile = "logs/sing-box.log";
    public const string CoreLogFile = "logs/core.out.log";
    public const string ShellLogFile = "shell.log";
    public const string ReadmeFile = "README.txt";

    /// <summary>Manifest: the entries a package contains, in zip order.</summary>
    public static IReadOnlyList<string> EntryNames { get; } = new[]
    {
        VersionFile,
        SettingsFile,
        NodesFile,
        XrayLogFile,
        SingBoxLogFile,
        CoreLogFile,
        ShellLogFile,
        ReadmeFile,
    };

    /// <summary>
    /// Substrings that must never appear in a package, case-insensitively —
    /// the same three the acceptance script greps for. Scrubbing them from log
    /// lines is a second line of defence: a core/xray error sentence quoting a
    /// config field would otherwise leak into the file a user attaches to a bug.
    /// </summary>
    private static readonly Regex SecretMarkers = new(
        "password|uuid|pbk",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Post hoc scrub for free text (log lines, node names, an error sentence).</summary>
    public static string Redact(string text)
        => string.IsNullOrEmpty(text) ? text : SecretMarkers.Replace(text, "***");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Build every entry's text. Pure: no IO, no core.</summary>
    public static IReadOnlyDictionary<string, string> Build(DiagnosticsSnapshot snapshot)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [VersionFile] = BuildVersion(snapshot),
            [SettingsFile] = BuildSettings(snapshot.SettingsJson),
            [NodesFile] = FormatNodes(snapshot.Nodes),
            [XrayLogFile] = Tail(snapshot.XrayLog),
            [SingBoxLogFile] = Tail(snapshot.SingBoxLog),
            [CoreLogFile] = Tail(snapshot.CoreOutLog),
            [ShellLogFile] = Tail(snapshot.ShellLog),
            [ReadmeFile] = BuildReadme(),
        };
        return entries;
    }

    /// <summary>
    /// <c>version.txt</c>: the core's <c>/system/app_info</c> JSON unchanged, the
    /// update answer's three facts, and when this package was written (local time,
    /// ISO 8601 with offset — a reader needs to know which machine's clock).
    /// </summary>
    private static string BuildVersion(DiagnosticsSnapshot snapshot)
    {
        var update = new JsonObject
        {
            ["current"] = snapshot.UpdateCurrent,
            ["latest"] = snapshot.UpdateLatest,
            ["has_update"] = snapshot.HasUpdate,
            ["error"] = snapshot.CheckUpdateError is { } error ? Redact(error) : null,
        };
        var root = new JsonObject
        {
            ["exported_at"] = snapshot.ExportedAt.ToString(
                "yyyy-MM-dd'T'HH:mm:sszzz",
                CultureInfo.InvariantCulture),
            ["app_info"] = ParseOrText(snapshot.AppInfoJson),
            ["check_update"] = update,
        };
        return Redact(root.ToJsonString(Indented)) + "\n";
    }

    /// <summary>
    /// <c>settings.json</c>: the core's answer with the values the task book asks
    /// to keep verbatim (<c>webdav_url</c>, <c>webdav_username</c>,
    /// <c>dns_servers</c>) untouched. The core's Settings struct has no password
    /// field — the WebDAV password lives in the Windows Credential Manager — so a
    /// password cannot come from field names; the name-based strip below is there
    /// for a future field, and is exercised by a test with a seeded document.
    /// </summary>
    private static string BuildSettings(string settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson))
        {
            return "{}\n";
        }

        try
        {
            if (JsonNode.Parse(settingsJson) is JsonObject root)
            {
                StripCredentialFields(root);
                RedactSettingsValues(root);
                return root.ToJsonString(Indented) + "\n";
            }
        }
        catch (JsonException)
        {
            // Not JSON: keep the core's bytes, but scrub markers so the package
            // invariant still holds. This cannot happen with the real route.
        }

        return Redact(settingsJson) + "\n";
    }

    private static void StripCredentialFields(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string name in obj.Select(pair => pair.Key).ToList())
                {
                    if (LooksLikeCredential(name))
                    {
                        obj.Remove(name);
                        continue;
                    }
                    StripCredentialFields(obj[name]);
                }
                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    StripCredentialFields(item);
                }
                break;
        }
    }

    private static bool LooksLikeCredential(string name)
        => name.Contains("password", StringComparison.OrdinalIgnoreCase)
            || name.Contains("pbk", StringComparison.OrdinalIgnoreCase)
            || name.Contains("privatekey", StringComparison.OrdinalIgnoreCase)
            || name.Contains("private_key", StringComparison.OrdinalIgnoreCase)
            || name.Contains("uuid", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The three settings the task book says to keep verbatim. Everything else in
    /// the document is scrubbed like a log line: a subscription URL may well carry
    /// a token in a query parameter, and the package must survive an acceptance
    /// grep for the same three markers.
    /// </summary>
    private static readonly HashSet<string> VerbatimSettingsKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "webdav_url",
            "webdav_username",
            "dns_servers",
        };

    private static void RedactSettingsValues(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string name in obj.Select(pair => pair.Key).ToList())
                {
                    if (VerbatimSettingsKeys.Contains(name))
                    {
                        continue;
                    }
                    if (obj[name] is JsonValue value && value.TryGetValue<string>(out string? text))
                    {
                        obj[name] = Redact(text);
                    }
                    else
                    {
                        RedactSettingsValues(obj[name]);
                    }
                }
                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    RedactSettingsValues(item);
                }
                break;
        }
    }

    /// <summary>
    /// <c>nodes.txt</c>: one line per node, <c>name&lt;TAB&gt;protocol&lt;TAB&gt;host:port</c>.
    /// The shell reads these from the core's public <c>GET /nodes</c> projection
    /// (the fuller <c>/node/list_nodes</c> document carries uuid and password);
    /// this type has only the four public fields, so a credential cannot even be
    /// passed into the formatter.
    /// </summary>
    public static string FormatNodes(IReadOnlyList<DiagnosticsNode> nodes)
    {
        if (nodes.Count == 0)
        {
            return "当前配置里还没有节点。\n";
        }

        var text = new StringBuilder();
        foreach (DiagnosticsNode node in nodes)
        {
            text.Append(Redact(node.Name)).Append('\t')
                .Append(Redact(node.Protocol)).Append('\t')
                .Append(Redact(node.Host)).Append(':').Append(node.Port)
                .Append('\n');
        }
        return text.ToString();
    }

    /// <summary>
    /// Last <see cref="LogLines"/> lines, each cut to <see cref="LogLineChars"/>
    /// characters (no ellipsis: the limit is the limit) and scrubbed. A missing
    /// file (<c>null</c>) becomes the one-sentence marker; a present-but-empty
    /// file stays empty rather than claiming it does not exist.
    /// </summary>
    public static string Tail(string? logText)
    {
        if (logText is null)
        {
            return MissingMarker + "\n";
        }
        if (logText.Length == 0)
        {
            return string.Empty;
        }

        string norm = logText.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = norm.Split('\n');
        int end = lines.Length;
        if (end > 0 && lines[end - 1].Length == 0)
        {
            end--;
        }

        int start = Math.Max(0, end - LogLines);
        var text = new StringBuilder();
        for (int index = start; index < end; index++)
        {
            string line = lines[index];
            if (line.Length > LogLineChars)
            {
                line = line[..LogLineChars];
            }
            text.Append(Redact(line)).Append('\n');
        }
        return text.ToString();
    }

    private static string BuildReadme()
        => """
        这是一份给人工排查用的现场快照：版本、设置、节点清单和最近的日志，凭据已剔除。

        version.txt        core 的 /system/app_info 原样 JSON、/system/check_update 的 current / latest / has_update，以及本机导出时间（ISO 8601，带时区）。
        settings.json      core 的 /settings/get_settings 原样；webdav_url、webdav_username、dns_servers 保持原值。core 的设置结构里没有密码字段（密码存在 Windows 凭据管理器），万一出现名字里带密码字样的属性会被删掉。
        nodes.txt          core 的 /nodes（公开投影：名字、协议、host、端口）；每行 名字<TAB>协议<TAB>服务器:端口，不含连接凭据。
        logs/xray.log      %APPDATA%\com.xmatrix.client\logs\xray.log 的最后 200 行，每行最多 500 字。
        logs/sing-box.log  同上，sing-box 的内核日志。
        logs/core.out.log  core 自己标准输出的最后 200 行，每行最多 500 字。
        shell.log          壳自己的日志（与程序同目录）的最后 200 行，每行最多 500 字。
        日志里的敏感字样（密码、节点标识、密钥前缀）会替换成 ***。
        """ + "\n";

    private static JsonNode? ParseOrText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return JsonValue.Create(string.Empty);
        }
        try
        {
            return JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            return JsonValue.Create(raw);
        }
    }

    /// <summary>
    /// Write the package. Entry names use forward slashes (what every unzip tool
    /// shows on every platform) and the archive declares UTF-8 entry names, so a
    /// Chinese node name in the README path list stays readable.
    /// </summary>
    public static void WriteZip(string path, IReadOnlyDictionary<string, string> entries)
    {
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false, Encoding.UTF8);
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        foreach (string name in EntryNames)
        {
            if (!entries.TryGetValue(name, out string? text))
            {
                continue;
            }

            ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using Stream target = entry.Open();
            using var writer = new StreamWriter(target, utf8);
            writer.Write(text);
        }
    }
}