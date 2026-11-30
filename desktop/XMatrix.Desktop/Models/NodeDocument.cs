using System.Text.Json;
using System.Text.Json.Nodes;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// 一个节点的完整线上形状：<c>POST /node/list_nodes</c> 返回的那个 Node，含
/// uuid / password / transport / security / tags。
///
/// 为什么不复用 <see cref="NodeItem"/>：<c>GET /nodes</c> 只给 id / name /
/// protocol（小写 slug）/ host / port 五个字段（src-tauri/src/core/endpoints.rs
/// 的 NodeView，且有测试钉住这五个 key），而编辑表单要回填凭据和 tags，
/// 少了这些字段提交一次就等于把节点改成空密码。所以读写各走一条通道。
///
/// 为什么手写 JSON 而不是给 tagged enum 写 converter：core 的 Protocol /
/// Transport / Security 都是 <c>#[serde(tag = "kind")]</c> 的内部标签枚举，
/// 变体名是 PascalCase（Vless / Ws / Tls …），负载形状随 kind 变化。用
/// JsonObject 逐字段摆出来，和 src-tauri/src/domain/node.rs 一一对得上，
/// 比六个变体各写一个 converter 更好核对。
/// </summary>
public sealed class NodeDocument
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Server { get; set; } = string.Empty;

    public int Port { get; set; }

    // ---- protocol -------------------------------------------------------

    /// <summary>Vless / Vmess / Trojan / Shadowsocks / Hysteria2 / Tuic.</summary>
    public string ProtocolKind { get; set; } = "Vless";

    public string Uuid { get; set; } = string.Empty;

    public string? Flow { get; set; }

    public int AlterId { get; set; }

    public string Password { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string? ObfsPassword { get; set; }

    public int? UpMbps { get; set; }

    public int? DownMbps { get; set; }

    public string? CongestionControl { get; set; }

    public string? UdpRelayMode { get; set; }

    // ---- transport ------------------------------------------------------

    /// <summary>Tcp / Ws / Grpc.</summary>
    public string TransportKind { get; set; } = "Tcp";

    public string WsPath { get; set; } = string.Empty;

    public string? WsHost { get; set; }

    public string GrpcServiceName { get; set; } = string.Empty;

    // ---- security -------------------------------------------------------

    /// <summary>None / Tls / Reality.</summary>
    public string SecurityKind { get; set; } = "None";

    public string? Sni { get; set; }

    public List<string> Alpn { get; set; } = [];

    public bool AllowInsecure { get; set; }

    public List<string> PinnedCertSha256 { get; set; } = [];

    public string PublicKey { get; set; } = string.Empty;

    public string ShortId { get; set; } = string.Empty;

    public string ServerName { get; set; } = string.Empty;

    public string Fingerprint { get; set; } = "chrome";

    public string SpiderX { get; set; } = "/";

    // ---- tags -----------------------------------------------------------

    public List<string> Tags { get; set; } = [];

    public string Endpoint => $"{Server}:{Port}";

    /// <summary>"VLESS · TCP · TLS" — the same three words the form shows.</summary>
    public string KindSummary =>
        $"{ProtocolLabelOf(ProtocolKind)} · {TransportLabelOf(TransportKind)} · {SecurityLabelOf(SecurityKind)}";

    // ---- vocabulary shared with the form --------------------------------

    /// <summary>The lowercase slug <c>GET /nodes</c> uses (endpoints.rs protocol_slug).</summary>
    public static string SlugOf(string kind) => kind switch
    {
        "Vless" => "vless",
        "Vmess" => "vmess",
        "Trojan" => "trojan",
        "Shadowsocks" => "shadowsocks",
        "Hysteria2" => "hysteria2",
        "Tuic" => "tuic",
        _ => kind.ToLowerInvariant(),
    };

    public static string ProtocolLabelOf(string kind) => kind switch
    {
        "Vless" => "VLESS",
        "Vmess" => "VMess",
        "Trojan" => "Trojan",
        "Shadowsocks" => "Shadowsocks",
        "Hysteria2" => "Hysteria2",
        "Tuic" => "TUIC",
        _ => kind,
    };

    public static string TransportLabelOf(string kind) => kind switch
    {
        "Tcp" => "TCP",
        "Ws" => "WebSocket",
        "Grpc" => "gRPC",
        _ => kind,
    };

    public static string SecurityLabelOf(string kind) => kind switch
    {
        "None" => Loc.T("nodes.security.none"),
        "Tls" => "TLS",
        "Reality" => "Reality",
        _ => kind,
    };

    /// <summary>
    /// New node id. The core's upsert_node matches by id and appends when it is
    /// unknown — it never invents one (src-tauri/src/services/node.rs:64-80), so
    /// the shell has to hand it a stable, unique id or a second "new" node would
    /// overwrite the first (both would carry the empty string).
    /// </summary>
    public static string NewId() => "node-" + Guid.NewGuid().ToString("N")[..8];

    public static NodeDocument NewNode() => new()
    {
        Id = NewId(),
        ProtocolKind = "Vless",
        TransportKind = "Tcp",
        SecurityKind = "None",
    };

    public NodeDocument Clone() => new()
    {
        Id = Id,
        Name = Name,
        Server = Server,
        Port = Port,
        ProtocolKind = ProtocolKind,
        Uuid = Uuid,
        Flow = Flow,
        AlterId = AlterId,
        Password = Password,
        Method = Method,
        ObfsPassword = ObfsPassword,
        UpMbps = UpMbps,
        DownMbps = DownMbps,
        CongestionControl = CongestionControl,
        UdpRelayMode = UdpRelayMode,
        TransportKind = TransportKind,
        WsPath = WsPath,
        WsHost = WsHost,
        GrpcServiceName = GrpcServiceName,
        SecurityKind = SecurityKind,
        Sni = Sni,
        Alpn = [.. Alpn],
        AllowInsecure = AllowInsecure,
        PinnedCertSha256 = [.. PinnedCertSha256],
        PublicKey = PublicKey,
        ShortId = ShortId,
        ServerName = ServerName,
        Fingerprint = Fingerprint,
        SpiderX = SpiderX,
        Tags = [.. Tags],
    };

    /// <summary>The card-facing item: five public fields plus the derived labels.</summary>
    public NodeItem ToNodeItem() => new()
    {
        Id = Id,
        Name = Name,
        Protocol = SlugOf(ProtocolKind),
        Host = Server,
        Port = Port,
        TagsText = string.Join(" · ", Tags),
        TransportLabel = TransportLabelOf(TransportKind),
        SecurityLabel = SecurityLabelOf(SecurityKind),
    };

    // ---- wire -----------------------------------------------------------

    /// <summary>The exact Node shape src-tauri/src/domain/node.rs accepts.</summary>
    public JsonObject ToJson()
    {
        JsonObject protocol = new() { ["kind"] = NormalizeProtocolKind(ProtocolKind) };
        switch ((string)protocol["kind"]!)
        {
            case "Vmess":
                protocol["uuid"] = Uuid;
                protocol["alter_id"] = AlterId;
                break;
            case "Trojan":
                protocol["password"] = Password;
                break;
            case "Shadowsocks":
                protocol["method"] = Method;
                protocol["password"] = Password;
                break;
            case "Hysteria2":
                protocol["password"] = Password;
                protocol["obfs_password"] = Maybe(ObfsPassword);
                protocol["up_mbps"] = UpMbps is int up ? JsonValue.Create(up) : null;
                protocol["down_mbps"] = DownMbps is int down ? JsonValue.Create(down) : null;
                break;
            case "Tuic":
                protocol["uuid"] = Uuid;
                protocol["password"] = Password;
                protocol["congestion_control"] = Maybe(CongestionControl);
                protocol["udp_relay_mode"] = Maybe(UdpRelayMode);
                break;
            default:
                protocol["kind"] = "Vless";
                protocol["uuid"] = Uuid;
                protocol["flow"] = Maybe(Flow);
                break;
        }

        JsonObject transport = new() { ["kind"] = Network(TransportKind, ["Tcp", "Ws", "Grpc"], "Tcp") };
        switch (transport["kind"]!.GetValue<string>())
        {
            case "Ws":
                transport["path"] = WsPath;
                transport["host"] = Maybe(WsHost);
                break;
            case "Grpc":
                transport["service_name"] = GrpcServiceName;
                break;
        }

        JsonObject security = new() { ["kind"] = Network(SecurityKind, ["None", "Tls", "Reality"], "None") };
        switch (security["kind"]!.GetValue<string>())
        {
            case "Tls":
                security["sni"] = Maybe(Sni);
                security["alpn"] = Strings(Alpn);
                security["allow_insecure"] = AllowInsecure;
                security["pinned_cert_sha256"] = Strings(PinnedCertSha256);
                break;
            case "Reality":
                security["public_key"] = PublicKey;
                security["short_id"] = ShortId;
                security["server_name"] = ServerName;
                // The core defaults these two when old data omits them; send the
                // same defaults rather than empty strings, which Reality rejects.
                security["fingerprint"] = string.IsNullOrWhiteSpace(Fingerprint) ? "chrome" : Fingerprint;
                security["spider_x"] = string.IsNullOrWhiteSpace(SpiderX) ? "/" : SpiderX;
                break;
        }

        return new JsonObject
        {
            ["id"] = Id,
            ["name"] = Name,
            ["server"] = Server,
            ["port"] = Port,
            ["protocol"] = protocol,
            ["transport"] = transport,
            ["security"] = security,
            ["tags"] = Strings(Tags),
        };
    }

    // ---- read -----------------------------------------------------------

    /// <summary>Parse one Node, tolerating optional fields an older core omits.</summary>
    public static NodeDocument Parse(JsonElement element)
    {
        NodeDocument document = new()
        {
            Id = Str(element, "id"),
            Name = Str(element, "name"),
            Server = Str(element, "server"),
            Port = (int)Math.Clamp(Number(element, "port"), 0, 65535),
        };

        if (element.TryGetProperty("protocol", out var protocol)
            && protocol.ValueKind == JsonValueKind.Object)
        {
            document.ProtocolKind = Network(Str(protocol, "kind"), ["Vless", "Vmess", "Trojan", "Shadowsocks", "Hysteria2", "Tuic"], "Vless");
            document.Uuid = Str(protocol, "uuid");
            document.Flow = Optional(protocol, "flow");
            document.AlterId = (int)Math.Clamp(Number(protocol, "alter_id"), 0, 65535);
            document.Password = Str(protocol, "password");
            document.Method = Str(protocol, "method");
            document.ObfsPassword = Optional(protocol, "obfs_password");
            document.UpMbps = OptionalNumber(protocol, "up_mbps");
            document.DownMbps = OptionalNumber(protocol, "down_mbps");
            document.CongestionControl = Optional(protocol, "congestion_control");
            document.UdpRelayMode = Optional(protocol, "udp_relay_mode");
        }

        if (element.TryGetProperty("transport", out var transport)
            && transport.ValueKind == JsonValueKind.Object)
        {
            document.TransportKind = Network(Str(transport, "kind"), ["Tcp", "Ws", "Grpc"], "Tcp");
            document.WsPath = Str(transport, "path");
            document.WsHost = Optional(transport, "host");
            document.GrpcServiceName = Str(transport, "service_name");
        }

        if (element.TryGetProperty("security", out var security)
            && security.ValueKind == JsonValueKind.Object)
        {
            document.SecurityKind = Network(Str(security, "kind"), ["None", "Tls", "Reality"], "None");
            document.Sni = Optional(security, "sni");
            document.Alpn = Strings(security, "alpn");
            document.AllowInsecure = Flag(security, "allow_insecure");
            document.PinnedCertSha256 = Strings(security, "pinned_cert_sha256");
            document.PublicKey = Str(security, "public_key");
            document.ShortId = Str(security, "short_id");
            document.ServerName = Str(security, "server_name");
            document.Fingerprint = Str(security, "fingerprint") is { Length: > 0 } fingerprint ? fingerprint : "chrome";
            document.SpiderX = Str(security, "spider_x") is { Length: > 0 } spider ? spider : "/";
        }

        document.Tags = Strings(element, "tags");
        return document;
    }

    public static List<NodeDocument> ParseList(string json)
    {
        List<NodeDocument> documents = [];
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return documents;
        }
        foreach (JsonElement element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                documents.Add(Parse(element));
            }
        }
        return documents;
    }

    // ---- small JSON helpers ---------------------------------------------

    /// <summary>A null JsonNode serialises as JSON null, which is what serde's Option wants.</summary>
    private static JsonNode? Maybe(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : JsonValue.Create(value);

    private static JsonArray Strings(IEnumerable<string> values)
    {
        JsonArray array = [];
        foreach (string value in values)
        {
            string trimmed = value.Trim();
            if (trimmed.Length > 0)
            {
                array.Add(trimmed);
            }
        }
        return array;
    }

    private static string NormalizeProtocolKind(string kind) => kind switch
    {
        "Vless" or "Vmess" or "Trojan" or "Shadowsocks" or "Hysteria2" or "Tuic" => kind,
        _ => "Vless",
    };

    private static string Network(string kind, string[] allowed, string fallback)
        => allowed.Contains(kind, StringComparer.Ordinal) ? kind : fallback;

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>Option&lt;String&gt;: absent and empty both mean "not set".</summary>
    private static string? Optional(JsonElement element, string name)
    {
        string value = Str(element, name);
        return value.Length == 0 ? null : value;
    }

    private static long Number(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt64(out long parsed)
            ? parsed
            : 0L;

    private static int? OptionalNumber(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt32(out int parsed)
            ? parsed
            : null;

    private static bool Flag(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value)
           && value.ValueKind is JsonValueKind.True or JsonValueKind.False
           && value.GetBoolean();

    private static List<string> Strings(JsonElement element, string name)
    {
        List<string> values = [];
        if (!element.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return values;
        }
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text)
            {
                values.Add(text);
            }
        }
        return values;
    }
}