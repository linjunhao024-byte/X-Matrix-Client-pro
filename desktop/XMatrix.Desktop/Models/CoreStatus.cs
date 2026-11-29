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

        var proxy = new ProxyStatus(false, string.Empty);
        if (root.TryGetProperty("proxy", out var proxyValue) && proxyValue.ValueKind == JsonValueKind.Object)
        {
            bool active = proxyValue.TryGetProperty("active", out var activeValue)
                          && activeValue.ValueKind == JsonValueKind.True;
            string server = proxyValue.TryGetProperty("server", out var serverValue)
                            && serverValue.ValueKind == JsonValueKind.String
                ? serverValue.GetString() ?? string.Empty
                : string.Empty;
            proxy = new ProxyStatus(active, server);
        }

        return new CoreStatus(running, kind, nodeName, nodeId, pid, mixedPort, proxy, mode);
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

public sealed record ProxyStatus(bool Active, string Server);
