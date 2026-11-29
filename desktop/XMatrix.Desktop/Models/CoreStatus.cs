using System.Text.Json;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// The `/status` payload: the Rust `EngineStatus` (snake_case, flattened) plus
/// the proxy block. Parsed by hand instead of by attribute so a field added on
/// the core side cannot make the whole window fail to deserialize.
/// </summary>
public sealed record CoreStatus(
    bool Running,
    string? Kind,
    string? NodeName,
    string? NodeId,
    int Pid,
    int MixedPort,
    ProxyStatus Proxy,
    string? Mode)
{
    /// <summary>
    /// The rest of what the kernel was started with. `/status` carries these so
    /// the settings page can say which saved fields the running kernel does not
    /// have yet; they are copied here instead of being read again from a second
    /// endpoint, because one snapshot is one truth.
    /// </summary>
    public EngineRuntime Runtime { get; init; } = EngineRuntime.Empty;

    public string EngineText => Running
        ? $"{Loc.T("common.running")} · {KindLabel}" + (string.IsNullOrEmpty(NodeName) ? "" : $" · {NodeName}")
        : Loc.T("common.stopped");

    public string KindLabel => Kind switch
    {
        "xray" => "Xray",
        "sing-box" => "sing-box",
        null or "" => "—",
        _ => Kind,
    };

    public string ProxyText => Proxy.Active
        ? string.IsNullOrEmpty(Proxy.Server) ? Loc.T("settings.proxyOn") : $"{Loc.T("settings.proxyOn")} · {Proxy.Server}"
        : Loc.T("settings.proxyOff");

    /// <summary>rule/global/direct → the label tokens.css-based UI uses.</summary>
    public static string ModeLabel(string? mode) => mode switch
    {
        "rule" => Loc.T("settings.mode.rule"),
        "global" => Loc.T("settings.mode.global"),
        "direct" => Loc.T("settings.mode.direct"),
        null or "" => "—",
        _ => mode,
    };

    public static CoreStatus FromJson(JsonElement root)
    {
        bool running = root.TryGetProperty("running", out var runningValue)
                       && runningValue.ValueKind == JsonValueKind.True;
        string? kind = ReadString(root, "kind");
        string? nodeName = ReadString(root, "node_name");
        string? nodeId = ReadString(root, "node_id");
        string? mode = ReadString(root, "mode");
        int pid = root.TryGetProperty("pid", out var pidValue) && pidValue.TryGetInt32(out var parsedPid)
            ? parsedPid
            : 0;
        int mixedPort = root.TryGetProperty("mixed_port", out var portValue) && portValue.TryGetInt32(out var parsedPort)
            ? parsedPort
            : 0;

        var proxy = new ProxyStatus(false, false, string.Empty);
        if (root.TryGetProperty("proxy", out var proxyValue) && proxyValue.ValueKind == JsonValueKind.Object)
        {
            bool active = proxyValue.TryGetProperty("active", out var activeValue)
                          && activeValue.ValueKind == JsonValueKind.True;
            bool enabled = proxyValue.TryGetProperty("enabled", out var enabledValue)
                           && enabledValue.ValueKind == JsonValueKind.True;
            string server = proxyValue.TryGetProperty("server", out var serverValue)
                            && serverValue.ValueKind == JsonValueKind.String
                ? serverValue.GetString() ?? string.Empty
                : string.Empty;
            proxy = new ProxyStatus(active, enabled, server);
        }

        return new CoreStatus(running, kind, nodeName, nodeId, pid, mixedPort, proxy, mode)
        {
            Runtime = EngineRuntime.FromJson(root),
        };
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

/// <summary>
/// The system-proxy block of `/status`: `active` means this process holds the
/// registry snapshot it wrote, `enabled` means Windows routes through a proxy
/// right now (whoever wrote it), `server` is the registry's ProxyServer value.
/// </summary>
public sealed record ProxyStatus(bool Active, bool Enabled, string Server);

/// <summary>
/// Fields a restart would change. Kept separate from <see cref="CoreStatus"/>
/// because they are only used by the "saved ≠ running" comparison; the header
/// cards keep reading the flat record above.
/// </summary>
public sealed record EngineRuntime(
    int MixedPort,
    int HttpPort,
    int SocksPort,
    int ApiPort,
    string LogLevel,
    bool AllowLan,
    string DnsServers,
    bool MuxEnabled,
    int MuxConcurrency,
    bool FragmentEnabled,
    string FragmentLength,
    string FragmentInterval,
    string TestUrl)
{
    public static EngineRuntime Empty { get; } = new(0, 0, 0, 0, string.Empty, false, string.Empty, false, 0, false, string.Empty, string.Empty, string.Empty);

    public static EngineRuntime FromJson(JsonElement root)
    {
        return new EngineRuntime(
            ReadInt(root, "mixed_port"),
            ReadInt(root, "http_port"),
            ReadInt(root, "socks_port"),
            ReadInt(root, "api_port"),
            ReadText(root, "log_level"),
            ReadBool(root, "allow_lan"),
            ReadText(root, "dns_servers"),
            ReadBool(root, "mux_enabled"),
            ReadInt(root, "mux_concurrency"),
            ReadBool(root, "fragment_enabled"),
            ReadText(root, "fragment_length"),
            ReadText(root, "fragment_interval"),
            ReadText(root, "test_url"));
    }

    private static int ReadInt(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed) ? parsed : 0;

    private static bool ReadBool(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string ReadText(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}