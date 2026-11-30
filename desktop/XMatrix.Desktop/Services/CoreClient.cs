using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>What a running core publishes in `%APPDATA%\com.xmatrix.client\core.endpoint`.</summary>
public sealed record CoreEndpoint(int Port, string Token, int Pid)
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "com.xmatrix.client",
        "core.endpoint");

    /// <summary>
    /// Read the endpoint file, or return null when no core is running. A file
    /// that exists but cannot be parsed is also "no usable core": pretending we
    /// read it would send the token to the wrong port.
    /// </summary>
    public static CoreEndpoint? TryRead(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            var endpoint = JsonSerializer.Deserialize<CoreEndpoint>(
                text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return endpoint is { Port: > 0 } ? endpoint : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>The core answered with its `{"error":{"code","message"}}` envelope.</summary>
public sealed class CoreException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>One row of `POST /node/test_nodes_latency`.</summary>
public sealed record NodeLatency(string Id, int? Ms, string? Error);

/// <summary>One stored probe: `POST /node/node_probes` values.</summary>
public sealed record NodeProbe(int? DelayMs, long At, string Kind);

/// <summary>
/// One row of `POST /engine/engine_binaries`. The core's <c>EngineBinary</c> has
/// exactly four fields — kind, name, path, present — and no "is executable"
/// flag, so presence is the only thing this answer can honestly say.
/// </summary>
public sealed record EngineBinaryInfo(string Kind, string Name, string Path, bool Present);

/// <summary>
/// Answer of <c>POST /import/import_preview</c>: what the core could parse.
/// Nothing here has been written yet; the dialog shows these four counts.
/// </summary>
public sealed record ImportPreviewResult(
    IReadOnlyList<NodeDocument> Nodes,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<string> Groups,
    IReadOnlyList<string> Rules);

/// <summary>
/// Answer of <c>POST /import/import_nodes</c>: what the core actually wrote.
/// <see cref="Nodes"/> is the full list after the write, in server order.
/// </summary>
public sealed record ImportOutcome(
    int Imported,
    int Duplicates,
    int Groups,
    int Rules,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<NodeDocument> Nodes);

/// <summary>
/// The five routes from the P0 task, typed for the window. One instance per
/// core endpoint; disposing it releases the loopback connection pool.
/// </summary>
public sealed class CoreClient : IDisposable
{
    private readonly HttpClient _http;
    private HttpClient? _slow;

    // Matches the snake_case payloads. PropertyNameCaseInsensitive is not
    // enough on its own (it does not fold `_`), but the new models carry
    // explicit [JsonPropertyName] names, so plain case folding is all we need.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public CoreClient(CoreEndpoint endpoint)
    {
        Endpoint = endpoint;
        // A loopback API must never go through a proxy: on a freshly installed
        // machine the WinINET setting or a stray *_PROXY variable is enough to
        // turn every core call into "an error occurred while sending the
        // request".
        var handler = new HttpClientHandler { UseProxy = false };
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri($"http://127.0.0.1:{endpoint.Port}/"),
            Timeout = TimeSpan.FromSeconds(5),
        };
        _http.DefaultRequestHeaders.Add("X-Core-Token", endpoint.Token);
        // The core answers one request per connection and closes; telling
        // HttpClient that up front stops it from reusing the socket for the
        // very next call, which surfaced as "the connection was aborted".
        _http.DefaultRequestHeaders.ConnectionClose = true;
    }

    public CoreEndpoint Endpoint { get; }

    public async Task<List<NodeItem>> GetNodesAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync("nodes", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var nodes = await response.Content.ReadFromJsonAsync<List<NodeItem>>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
            cancellationToken);
        return nodes ?? [];
    }

    // ---- nodes: reads and writes ----------------------------------------
    //
    // Every write route answers with the whole node list, and the window repaints
    // from that answer instead of patching its own copy. Three traits of the core
    // shaped these signatures:
    //   * upsert_node matches by id and appends when the id is unknown — it never
    //     invents one, so a brand-new node already carries an id
    //     (NodeDocument.NewId), otherwise two "new" nodes would both be "" and
    //     the second would overwrite the first;
    //   * node_delay_offline starts a throwaway kernel and can take tens of
    //     seconds, so it goes through SlowHttp() rather than the 5 s client;
    //   * the errors arrive in the same `{"error":{...}}` envelope, so the
    //     caller shows `CoreException.Message` verbatim.

    /// <summary>
    /// Full documents (credentials, transport, security, tags) from
    /// <c>POST /node/list_nodes</c>. <c>GET /nodes</c> cannot be used for the
    /// edit form: its NodeView carries only five public fields.
    /// </summary>
    public async Task<List<NodeDocument>> ListNodesAsync(CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { });
        using var response = await _http.PostAsync("node/list_nodes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return NodeDocument.ParseList(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    public async Task<List<NodeDocument>> UpsertNodeAsync(
        NodeDocument node,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { node = node.ToJson() });
        using var response = await _http.PostAsync("node/upsert_node", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return NodeDocument.ParseList(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>
    /// Parse the typed text without writing anything. The core decides whether
    /// it is a line-per-link list or a whole Clash / sing-box document; the
    /// window must not guess, so the raw string is sent unchanged.
    /// </summary>
    public async Task<ImportPreviewResult> ImportPreviewAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { text });
        using var response = await _http.PostAsync("import/import_preview", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new ImportPreviewResult(
            ParseNodeArray(root, "nodes"),
            ReadStringArray(root, "skipped"),
            ReadStringArray(root, "groups"),
            ReadStringArray(root, "rules"));
    }

    /// <summary>
    /// Write what <see cref="ImportPreviewAsync"/> saw. The core de-duplicates
    /// by name + server + port, so <see cref="ImportOutcome.Imported"/> can be
    /// smaller than the preview count — the dialog reports both numbers.
    /// </summary>
    public async Task<ImportOutcome> ImportNodesAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { text });
        using var response = await _http.PostAsync("import/import_nodes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new ImportOutcome(
            ReadCount(root, "imported"),
            ReadCount(root, "duplicates"),
            ReadCount(root, "groups"),
            ReadCount(root, "rules"),
            ReadStringArray(root, "skipped"),
            ParseNodeArray(root, "nodes"));
    }

    private static List<NodeDocument> ParseNodeArray(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? NodeDocument.ParseList(value.GetRawText())
            : [];

    private static List<string> ReadStringArray(JsonElement root, string name)
    {
        var items = new List<string>();
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                items.Add(element.GetString() ?? string.Empty);
            }
        }

        return items;
    }

    /// <summary>The core counts with f64 on the wire; the window only shows whole numbers.</summary>
    private static int ReadCount(JsonElement root, string name)
        => root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number)
            ? (int)Math.Round(number)
            : 0;

    public async Task<List<NodeDocument>> DeleteNodesAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { ids });
        using var response = await _http.PostAsync("node/delete_nodes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return NodeDocument.ParseList(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Move one node by <paramref name="delta"/> rows; the core clamps silently.</summary>
    public async Task<List<NodeDocument>> MoveNodeAsync(
        string nodeId,
        int delta,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { id = nodeId, delta });
        using var response = await _http.PostAsync("node/move_node", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return NodeDocument.ParseList(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    public async Task<List<NodeDocument>> TagNodesAsync(
        IReadOnlyList<string> ids,
        string tag,
        bool remove,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { ids, tag, remove });
        using var response = await _http.PostAsync("node/tag_nodes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return NodeDocument.ParseList(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>The stored probe table, keyed by node id.</summary>
    public async Task<Dictionary<string, NodeProbe>> GetNodeProbesAsync(CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { });
        using var response = await _http.PostAsync("node/node_probes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return ParseProbes(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Clears the probe table — an empty <paramref name="ids"/> means all of them, as in the core.</summary>
    public async Task<Dictionary<string, NodeProbe>> ClearNodeProbesAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { ids });
        using var response = await _http.PostAsync("node/clear_node_probes", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return ParseProbes(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>
    /// Share links for the given nodes, one per line (<c>POST /node/export_node_links</c>).
    /// An empty selection and an unknown id both fail in the core with a sentence
    /// shown verbatim; a protocol that cannot be expressed as a link fails too.
    /// The core answers with a JSON string (the links joined by "\n"), so the raw
    /// body is unwrapped before returning.
    /// </summary>
    public async Task<string> ExportNodeLinksAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { ids });
        using var response = await _http.PostAsync("node/export_node_links", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        return UnwrapTextBody(raw);
    }

    /// <summary>
    /// The core serialises its string result as JSON, so a successful body is a
    /// quoted string with escaped newlines ("vless://a\nvless://b"). Unquote it
    /// when it looks like a JSON string; otherwise hand the text back untouched.
    /// </summary>
    private static string UnwrapTextBody(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            try
            {
                return JsonSerializer.Deserialize<string>(trimmed) ?? string.Empty;
            }
            catch (JsonException)
            {
                return raw;
            }
        }

        return raw;
    }

    /// <summary>
    /// Delay measured by a throwaway kernel going through the node
    /// (<c>POST /node/node_delay_offline</c>). While the real kernel runs the core
    /// refuses and that sentence comes back verbatim; SlowHttp is deliberate
    /// because the probe really dials out.
    /// </summary>
    public async Task<int?> NodeDelayOfflineAsync(string nodeId, CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { id = nodeId });
        using var response = await SlowHttp().PostAsync("node/node_delay_offline", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return int.TryParse(text, out var milliseconds) ? milliseconds : null;
    }

    /// <summary>
    /// Real delay through the *running* kernel's HTTP inbound
    /// (<c>POST /engine/proxy_latency</c>). With the kernel off the core answers
    /// 500 and its own sentence (Loc.T("groups.delay.noKernelHint"))
    /// comes back verbatim; that refusal happens before any dialling, so the fast
    /// pool is enough here.
    /// </summary>
    public async Task<int?> ProxyLatencyAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/proxy_latency",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return int.TryParse(text, out var milliseconds) ? milliseconds : null;
    }

    /// <summary>
    /// Throughput through the running kernel, in bytes per second
    /// (<c>POST /engine/proxy_speed</c>). This one downloads for real, which the
    /// core budgets in tens of seconds, so it rides <see cref="SlowHttp"/>.
    /// </summary>
    public async Task<double?> ProxySpeedAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "engine/proxy_speed",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var bytesPerSecond)
               && bytesPerSecond > 0
            ? bytesPerSecond
            : null;
    }

    /// <summary>
    /// Real delay of one node measured by the *running* kernel
    /// (<c>POST /engine/node_delay</c>). The core only measures the current node
    /// or a member of an enabled group, and only under sing-box; either refusal
    /// arrives as its own sentence and is shown as is. SlowHttp because the
    /// kernel really dials out.
    /// </summary>
    public async Task<int?> NodeDelayAsync(string nodeId, CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { id = nodeId });
        using var response = await SlowHttp().PostAsync("engine/node_delay", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return int.TryParse(text, out var milliseconds) ? milliseconds : null;
    }

    /// <summary>
    /// The kernels this build can drive (<c>POST /engine/engine_kinds</c>). The
    /// core answers a bare array of serde spellings: "xray", "sing-box".
    /// </summary>
    public async Task<IReadOnlyList<string>> GetEngineKindsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/engine_kinds",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<string>(response, cancellationToken);
    }

    /// <summary>
    /// Where each kernel binary is expected and whether it is there
    /// (<c>POST /engine/engine_binaries</c>). Cheap: the core only stats paths.
    /// </summary>
    public async Task<IReadOnlyList<EngineBinaryInfo>> GetEngineBinariesAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/engine_binaries",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<EngineBinaryInfo>(response, cancellationToken);
    }

    /// <summary>
    /// What <c>xray version</c> / <c>sing-box version</c> printed
    /// (<c>POST /engine/engine_version</c>). The core spawns the kernel for this,
    /// so it is called on demand and cached by the window; a missing binary comes
    /// back as "找不到 xray 内核文件：…" verbatim.
    /// </summary>
    public async Task<string> GetEngineVersionAsync(string kind, CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { kind });
        using var response = await _http.PostAsync("engine/engine_version", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        return UnwrapTextBody(raw);
    }

    // ---- kernel update + kernel service (P4-S9) ---------------------------
    //
    // Both install calls are long: the kernel update is a 17–33 MB download
    // that can take minutes on a slow link (the core's own budget is 120s), and
    // installing the service waits for the SCM to report RUNNING. They use the
    // 200-second pool so the ordinary 5-second budget cannot cut them short.
    // kernel_check fetches the release metadata (the core caps it at 30s), so it
    // uses the same slow pool — a dead network fails in seconds, not in 5.

    /// <summary>
    /// What upstream publishes for one kernel and what this machine has
    /// (<c>POST /kernel/kernel_check</c>, body <c>{"kind":"xray"|"sing-box"}</c>).
    /// Read-only: the core touches neither file nor store.
    /// </summary>
    public async Task<KernelRelease> KernelCheckAsync(string kind, CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { kind });
        using var response = await SlowHttp().PostAsync("kernel/kernel_check", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<KernelRelease>(response, cancellationToken);
    }

    /// <summary>
    /// Download the newest official kernel and put it where the runtime spawns
    /// it (<c>POST /kernel/kernel_install</c>). SlowHttp for the same reason as
    /// above. A custom binary path is refused by the core before any network
    /// traffic, and that sentence arrives here as a <see cref="CoreException"/>.
    /// </summary>
    public async Task<KernelUpdate> KernelInstallAsync(string kind, CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { kind });
        using var response = await SlowHttp().PostAsync("kernel/kernel_install", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<KernelUpdate>(response, cancellationToken);
    }

    /// <summary>
    /// The installed/running state of the kernel service
    /// (<c>POST /service/service_state</c>). Read-only: it asks the SCM and the
    /// registry, it does not write store.json or start anything.
    /// </summary>
    public async Task<ServiceState> GetServiceStateAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "service/service_state",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ServiceState>(response, cancellationToken);
    }

    /// <summary>
    /// Install and start the kernel service (<c>POST /service/service_install</c>).
    /// Non-admin comes back as the core's own sentence; SlowHttp because the
    /// call waits for the SCM to report RUNNING (the core probes up to 3s).
    /// </summary>
    public async Task<ServiceState> InstallServiceAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "service/service_install",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ServiceState>(response, cancellationToken);
    }

    /// <summary>
    /// Stop and remove the kernel service (<c>POST /service/service_uninstall</c>).
    /// </summary>
    public async Task<ServiceState> UninstallServiceAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "service/service_uninstall",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ServiceState>(response, cancellationToken);
    }

    /// <summary>
    /// The document that *would* be handed to the kernel, rendered in memory
    /// (<c>POST /engine/engine_config_preview</c>). Nothing is written to disk.
    /// The core's <c>PreviewArgs</c> is <c>rename_all = "camelCase"</c>, so the
    /// second field is <c>nodeId</c>, not the task sheet's <c>node_id</c>.
    /// </summary>
    public async Task<string> PreviewEngineConfigAsync(
        string kind,
        string nodeId,
        CancellationToken cancellationToken = default)
    {
        using var body = JsonBody(new { kind, nodeId });
        using var response = await _http.PostAsync(
            "engine/engine_config_preview",
            body,
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        return UnwrapTextBody(raw);
    }

    private static Dictionary<string, NodeProbe> ParseProbes(string json)
    {
        Dictionary<string, NodeProbe> probes = new(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return probes;
        }

        foreach (var entry in document.RootElement.EnumerateObject())
        {
            if (entry.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            int? delay = entry.Value.TryGetProperty("delay_ms", out var milliseconds)
                         && milliseconds.ValueKind == JsonValueKind.Number
                         && milliseconds.TryGetInt32(out var parsed)
                ? Math.Max(0, parsed)
                : null;
            long at = entry.Value.TryGetProperty("at", out var stamp)
                      && stamp.ValueKind == JsonValueKind.Number
                      && stamp.TryGetInt64(out var seconds)
                ? seconds
                : 0L;
            string kind = entry.Value.TryGetProperty("kind", out var kindElement)
                          && kindElement.ValueKind == JsonValueKind.String
                ? kindElement.GetString() ?? "tcp"
                : "tcp";
            probes[entry.Name] = new NodeProbe(delay, at, kind);
        }

        return probes;
    }

    public async Task<CoreStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync("status", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return CoreStatus.FromJson(document.RootElement);
    }

    public async Task StartAsync(string nodeId, string kind, CancellationToken cancellationToken = default)
    {
        // PostAsJsonAsync leaves the length unknown, and HttpClient then sends
        // the body chunked; the core reads `Content-Length` and saw an empty
        // body ("请求体不是合法 JSON"). Serialising here hands it a length.
        var payload = JsonSerializer.Serialize(new { kind, nodeId });
        using var body = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("engine/start", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/stop",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>
    /// Restart the kernel so the stored settings take effect (`engine_apply` is
    /// stop-then-start on the core side, and it is the only route that re-reads
    /// settings.json). The answer is the new `/status` payload; the caller swaps
    /// it in instead of polling, so the page cannot show "restarted" before the
    /// kernel is really up.
    /// </summary>
    public async Task<CoreStatus> EngineApplyAsync(
        string nodeId,
        string kind,
        CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { kind, nodeId });
        using var body = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("engine/engine_apply", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return CoreStatus.FromJson(document.RootElement);
    }

    /// <summary>
    /// Who owns the Windows proxy right now, per the core. Separate from the
    /// `/status` proxy block because only this route knows the PAC URL and
    /// whether a snapshot is on disk.
    /// </summary>
    public async Task<SystemProxyInfo> GetSystemProxyStatusAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "sysproxy/system_proxy_status",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return SystemProxyInfo.FromJson(document.RootElement);
    }

    /// <summary>
    /// Give the proxy back: restore the registry snapshot, then answer with the
    /// state that is really there now. Idempotent on the core side, so calling
    /// it when nothing was taken is a truthful no-op rather than an error.
    /// </summary>
    public async Task<SystemProxyInfo> DisableSystemProxyAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "sysproxy/system_proxy_disable",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return SystemProxyInfo.FromJson(document.RootElement);
    }

    /// <summary>
    /// Read the saved proxy mode only. The settings page is P2-later, so this
    /// asks for the document and picks one field; nothing here writes settings.
    /// </summary>
    public async Task<string?> GetSettingsModeAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "settings/get_settings",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        if (root.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String)
        {
            return mode.GetString();
        }
        // Older cores may wrap the document; accept that shape too.
        if (root.TryGetProperty("settings", out var settings)
            && settings.ValueKind == JsonValueKind.Object
            && settings.TryGetProperty("mode", out var nested)
            && nested.ValueKind == JsonValueKind.String)
        {
            return nested.GetString();
        }
        return null;
    }

    /// <summary>TCP-handshake latency for one node; the core returns a bare u32.</summary>
    public async Task<int?> TestNodeLatencyAsync(string nodeId, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { id = nodeId });
        using var body = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("node/test_node_latency", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return int.TryParse(text, out var ms) ? ms : null;
    }

    /// <summary>One row per id, each with either a number or the core's error.</summary>
    public async Task<List<NodeLatency>> TestNodesLatencyAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { ids });
        using var body = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("node/test_nodes_latency", body, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        var rows = new List<NodeLatency>();
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return rows;
        }
        foreach (var row in document.RootElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                continue;
            }
            string id = row.TryGetProperty("id", out var idValue) && idValue.ValueKind == JsonValueKind.String
                ? idValue.GetString() ?? string.Empty
                : string.Empty;
            int? ms = row.TryGetProperty("ms", out var msValue)
                      && msValue.ValueKind == JsonValueKind.Number
                      && msValue.TryGetInt32(out var parsed)
                ? parsed
                : null;
            string? error = row.TryGetProperty("error", out var errorValue)
                            && errorValue.ValueKind == JsonValueKind.String
                ? errorValue.GetString()
                : null;
            if (id.Length > 0)
            {
                rows.Add(new NodeLatency(id, ms, error));
            }
        }
        return rows;
    }

    public async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "shutdown",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>
    /// <c>GET /health</c>: the liveness probe. The router answers
    /// <c>{"ok":true,"version":"…"}</c> and, like every other route, requires the
    /// token header. Used before a launch and while waiting for one, so an endpoint
    /// file left behind by a crashed core is never mistaken for a live one.
    /// </summary>
    public async Task<bool> HealthAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync("health", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        string text = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Object
               && document.RootElement.TryGetProperty("ok", out var ok)
               && ok.ValueKind == JsonValueKind.True;
    }

    // ── subscriptions ────────────────────────────────────────────────────────
    // Every one of these routes is POST; the task brief wrote GET, the router
    // does not have a GET for them.

    public async Task<List<SubscriptionItem>> GetSubscriptionsAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "subscription/list_subscriptions",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<SubscriptionItem>(response, cancellationToken);
    }

    /// <summary>Creating returns the whole list, not just the new row.</summary>
    public async Task<List<SubscriptionItem>> CreateSubscriptionAsync(
        string name,
        string url,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "subscription/create_subscription",
            JsonBody(new { name, url }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<SubscriptionItem>(response, cancellationToken);
    }

    public async Task<List<SubscriptionItem>> DeleteSubscriptionAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "subscription/delete_subscription",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<SubscriptionItem>(response, cancellationToken);
    }

    /// <summary>
    /// One source, pulled now. On failure the core answers 500 with its own
    /// sentence and — unlike refresh_due — does not persist last_error, so the
    /// caller has to put that message on the row itself.
    /// </summary>
    public async Task<RefreshOutcome> RefreshSubscriptionAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        // A pull is a network fetch done by the core, so it gets the slow pool:
        // the 5 s fast budget would time the UI out long before the core answers.
        using var response = await SlowHttp().PostAsync(
            "subscription/refresh_subscription",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var outcome = await response.Content.ReadFromJsonAsync<RefreshOutcome>(
            JsonOptions,
            cancellationToken);
        return outcome ?? throw new CoreException("bad_response", "core 没有返回更新结果");
    }

    /// <summary>
    /// Whole-row replace by `id`. The core re-validates name / url / regexes and
    /// rejects the write (store untouched) with its own sentence, which the
    /// window shows verbatim — this side deliberately does not second-guess the
    /// Rust regex dialect with .NET's.
    /// </summary>
    public async Task<List<SubscriptionItem>> UpsertSubscriptionAsync(
        SubscriptionItem subscription,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "subscription/upsert_subscription",
            JsonBody(new { subscription = subscription.ToUpsertPayload() }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<SubscriptionItem>(response, cancellationToken);
    }

    /// <summary>
    /// Refresh every source whose interval has elapsed. Only successes come back
    /// in the array; a failed source is recorded by the core as `last_error` on
    /// the row, so callers must re-list to see failures.
    /// </summary>
    public async Task<List<RefreshOutcome>> RefreshDueAsync(
        CancellationToken cancellationToken = default)
    {
        // Every due source is fetched by the core in this one call; the slow
        // pool is the only budget that a handful of sources can fit inside.
        using var response = await SlowHttp().PostAsync(
            "subscription/refresh_due",
            JsonBody(new { }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RefreshOutcome>(response, cancellationToken);
    }

    // ── profiles ─────────────────────────────────────────────────────────────

    public async Task<List<ProfileItem>> GetProfilesAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profiles_list",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProfileItem>(response, cancellationToken);
    }

    /// <summary>`from` is left out on purpose: this slice creates an empty profile.</summary>
    public async Task<ProfileItem> CreateProfileAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profile_create",
            JsonBody(new { name }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ProfileItem>(response, cancellationToken);
    }

    public async Task<ProfileItem> RenameProfileAsync(
        string id,
        string name,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profile_rename",
            JsonBody(new { id, name }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ProfileItem>(response, cancellationToken);
    }

    /// <summary>The core refuses to delete the active profile and returns its own 400.</summary>
    public async Task DeleteProfileAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profile_delete",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>Switching may restart or stop the core; the report says which.</summary>
    public async Task<SwitchReport> SwitchProfileAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profile_switch",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var report = await response.Content.ReadFromJsonAsync<SwitchReport>(
            JsonOptions,
            cancellationToken);
        return report ?? throw new CoreException("bad_response", "core 没有返回切换结果");
    }

    // ---- routing ----------------------------------------------------------
    //
    // Every mutating route answers the *whole* table (a bare JSON array), so
    // the caller never has to apply a delta itself. `test_domain` answers one
    // bare object; the sentence it implies is composed in the view.

    public async Task<List<RoutingRule>> GetRulesAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "routing/list_rules",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RoutingRule>(response, cancellationToken);
    }

    /// <summary>
    /// Create or replace one rule. The core keys `upsert` on `id` and does not
    /// mint one: a new rule must carry an id the caller made (the Vue frontend
    /// used <c>crypto.randomUUID()</c>, so this does <see cref="Guid"/>).
    /// </summary>
    public async Task<List<RoutingRule>> UpsertRuleAsync(
        RoutingRule rule,
        CancellationToken cancellationToken = default)
    {
        // `matcher.value` is a JSON number for port and a string otherwise;
        // serialising the model would send a string for both.
        object matcher = rule.Matcher.Kind == "port"
            ? new { kind = "port", value = ParsePort(rule.Matcher.ValueText) }
            : new { kind = rule.Matcher.Kind, value = rule.Matcher.ValueText };
        object action = rule.Action.Kind == "group"
            ? new { kind = "group", group_id = rule.Action.GroupId ?? string.Empty }
            : new { kind = rule.Action.Kind };
        var payload = new Dictionary<string, object?>
        {
            ["rule"] = new Dictionary<string, object?>
            {
                ["id"] = rule.Id,
                ["name"] = rule.Name,
                ["enabled"] = rule.Enabled,
                ["matcher"] = matcher,
                ["action"] = action,
            },
        };
        using var response = await _http.PostAsync(
            "routing/upsert_rule",
            JsonBody(payload),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RoutingRule>(response, cancellationToken);
    }

    /// <summary>0 is passed through on purpose: the core answers "端口必须大于 0".</summary>
    private static int ParsePort(string text)
        => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) ? port : 0;

    public async Task<List<RoutingRule>> DeleteRuleAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "routing/delete_rule",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RoutingRule>(response, cancellationToken);
    }

    /// <summary>One position up (-1) or down (+1); at an end the core answers "no change".</summary>
    public async Task<List<RoutingRule>> MoveRuleAsync(
        string id,
        int delta,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "routing/move_rule",
            JsonBody(new { id, delta }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RoutingRule>(response, cancellationToken);
    }

    public async Task<List<RoutingRule>> ToggleRuleAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "routing/toggle_rule",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RoutingRule>(response, cancellationToken);
    }

    public async Task<RuleTestResult> TestDomainAsync(
        string domain,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "routing/test_domain",
            JsonBody(new { domain }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<RuleTestResult>(response, cancellationToken);
    }

    // ---- processes ---------------------------------------------------------

    /// <summary>
    /// The process table the picker offers. One line per executable with its
    /// pids already merged by the core; the channel takes no arguments.
    /// </summary>
    public async Task<List<ProcessInfo>> ListProcessesAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "process/list_processes",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProcessInfo>(response, cancellationToken);
    }

    // ---- rule sets --------------------------------------------------------

    public async Task<List<RuleSet>> GetRuleSetsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/list_rule_sets",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RuleSet>(response, cancellationToken);
    }

    /// <summary>An empty <paramref name="url"/> makes a local set (body maintained here).</summary>
    public async Task<List<RuleSet>> CreateRuleSetAsync(
        string name,
        string url,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/create_rule_set",
            JsonBody(new { name, url }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RuleSet>(response, cancellationToken);
    }

    /// <summary>
    /// Replace a whole set. The wire key is <c>ruleSet</c>: the core's argument
    /// struct is `#[serde(rename_all = "camelCase")]`, so `{"rule_set": …}` is
    /// rejected with "missing field `ruleSet`" (verified against the live core).
    /// </summary>
    public async Task<List<RuleSet>> UpsertRuleSetAsync(
        RuleSet set,
        CancellationToken cancellationToken = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["ruleSet"] = new Dictionary<string, object?>
            {
                ["id"] = set.Id,
                ["name"] = set.Name,
                ["enabled"] = set.Enabled,
                ["source"] = set.Source,
                ["url"] = set.Url,
                ["update_interval_minutes"] = set.UpdateIntervalMinutes,
                ["updated_at_ms"] = set.UpdatedAtMs,
                ["entry_count"] = set.EntryCount,
                ["last_error"] = set.LastError,
            },
        };
        using var response = await _http.PostAsync(
            "ruleset/upsert_rule_set",
            JsonBody(payload),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RuleSet>(response, cancellationToken);
    }

    public async Task<List<RuleSet>> DeleteRuleSetAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/delete_rule_set",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RuleSet>(response, cancellationToken);
    }

    public async Task<List<RuleSet>> ToggleRuleSetAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/toggle_rule_set",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<RuleSet>(response, cancellationToken);
    }

    /// <summary>Replace a set's whole body; the core answers the updated row.</summary>
    public async Task<RuleSet> SetRuleSetTextAsync(
        string id,
        string text,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/set_rule_set_text",
            JsonBody(new { id, text }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<RuleSet>(response, cancellationToken);
    }

    /// <summary>
    /// Refetch a remote set (or re-parse a local one). A slow mirror can
    /// outlive the ordinary 5-second budget, so this uses the long pool.
    /// </summary>
    public async Task<RuleSet> RefreshRuleSetAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "ruleset/refresh_rule_set",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<RuleSet>(response, cancellationToken);
    }

    public async Task<List<GeoAsset>> GetGeoAssetsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "ruleset/geo_assets",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<GeoAsset>(response, cancellationToken);
    }

    /// <summary>
    /// Download both geo files. The core allows itself 180 s and tries several
    /// mirrors, so this waits up to 200 s — the longest single call in the app.
    /// </summary>
    public async Task<GeoUpdate> UpdateGeoAssetsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "ruleset/update_geo_assets",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<GeoUpdate>(response, cancellationToken);
    }

    // ---- proxy groups -----------------------------------------------------

    public async Task<List<ProxyGroup>> GetGroupsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "group/list_groups",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProxyGroup>(response, cancellationToken);
    }

    /// <summary>
    /// Create or replace a group. `selected` must be null or one of the ids in
    /// `members`; the core rejects anything else with "选中的节点不在成员里".
    /// The wire key is `group` (a plain struct, no camelCase rename).
    /// </summary>
    public async Task<List<ProxyGroup>> UpsertGroupAsync(
        ProxyGroup group,
        CancellationToken cancellationToken = default)
    {
        object payload = new
        {
            group = new
            {
                id = group.Id,
                name = group.Name,
                enabled = group.Enabled,
                kind = group.Kind,
                members = group.Members,
                selected = group.Selected,
            },
        };
        using var response = await _http.PostAsync(
            "group/upsert_group",
            JsonBody(payload),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProxyGroup>(response, cancellationToken);
    }

    public async Task<List<ProxyGroup>> DeleteGroupAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "group/delete_group",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProxyGroup>(response, cancellationToken);
    }

    /// <summary>
    /// Pick the member a Select group uses. The wire key is <c>nodeId</c>: the
    /// argument struct is `#[serde(rename_all = "camelCase")]`, so `node_id`
    /// would be rejected with "missing field `nodeId`".
    /// </summary>
    public async Task<List<ProxyGroup>> SelectGroupMemberAsync(
        string id,
        string nodeId,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "group/select_group_member",
            JsonBody(new { id, nodeId }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProxyGroup>(response, cancellationToken);
    }

    public async Task<List<ProxyGroup>> ToggleGroupAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "group/toggle_group",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<ProxyGroup>(response, cancellationToken);
    }

    /// <summary>
    /// Real delay of one whole strategy group, measured by a running sing-box.
    /// The core returns a single <c>u32</c> milliseconds value for the group's
    /// outbound — not one number per member — so this is an <c>int</c>.
    /// </summary>
    public async Task<int> GroupDelayAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/group_delay",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<int>(JsonOptions, cancellationToken);
    }

    // ---- connections & traffic -------------------------------------------

    /// <summary>
    /// One cumulative traffic snapshot plus the live connection table. Returns
    /// null when the core answered JSON <c>null</c> — that is how it says "no
    /// kernel is running", which is different from "a kernel with no traffic".
    /// </summary>
    public async Task<TrafficSample?> GetTrafficSampleAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/traffic_sample",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<TrafficSample?>(JsonOptions, cancellationToken);
    }

    public async Task<List<TrafficPoint>> GetTrafficHistoryAsync(
        double minutes,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/traffic_history",
            JsonBody(new { minutes }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadListAsync<TrafficPoint>(response, cancellationToken);
    }

    /// <summary>Wipe the minute-by-minute history file. Answers null on success.</summary>
    public async Task ClearTrafficHistoryAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/traffic_clear_history",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task CloseConnectionAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/close_connection",
            JsonBody(new { id }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task CloseConnectionsAsync(
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/close_connections",
            JsonBody(new { ids }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    // ---- engine logs ------------------------------------------------------

    /// <summary>
    /// The last <paramref name="lines"/> lines of the kernel log. The core reads
    /// the tail of `xray.log` / `sing-box.log` and clamps lines to 2000; a
    /// missing file is an empty string, not an error.
    /// </summary>
    public async Task<string> GetLogTailAsync(
        string kind,
        int lines,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/engine_log_tail",
            JsonBody(new { kind, lines }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<string>(JsonOptions, cancellationToken) ?? string.Empty;
    }

    /// <summary>
    /// The bytes written since <paramref name="since"/> (a byte cursor). Pass 0
    /// on the first call; then feed back the returned <c>size</c>. A <c>reset</c>
    /// result means the file shrank, so the caller must start over at 0.
    /// </summary>
    public async Task<LogDelta> GetLogDeltaAsync(
        string kind,
        double since,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/engine_log_delta",
            JsonBody(new { kind, since }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<LogDelta>(response, cancellationToken);
    }

    /// <summary>
    /// Truncate the kernel log. A missing file is fine; in service mode the log
    /// is written by SYSTEM and the core answers the exact permission sentence.
    /// </summary>
    public async Task ClearLogAsync(
        string kind,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "engine/engine_log_clear",
            JsonBody(new { kind }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    // ---- profile merge overlay -------------------------------------------

    /// <summary>
    /// Store the YAML fragment that is merged into the kernel config's top
    /// level. The read-back is the `merge` field of `profiles_list`.
    /// </summary>
    public async Task<ProfileItem> SetProfileMergeAsync(
        string id,
        string text,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "profile/profile_merge_set",
            JsonBody(new { id, text }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ProfileItem>(response, cancellationToken);
    }

    // ---- settings ---------------------------------------------------------

    /// <summary>
    /// The whole settings document, exactly as the core stores it. Kept as a
    /// mutable JsonObject so the page can carry the fields it does not edit
    /// (`mode`, `last_node_id`, `last_engine`) through a save untouched.
    /// </summary>
    public async Task<JsonObject> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "settings/get_settings",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadSettingsDocumentAsync(response, cancellationToken);
    }

    /// <summary>
    /// Write the whole document. The body is `{"settings":…,"webdavPassword":…}` —
    /// camelCase on that one key because `SaveSettingsArgs` renames it — and the
    /// answer is the document the core actually persisted. That read-back is
    /// what the page shows as 「已保存」, not the form's own values.
    /// </summary>
    public async Task<JsonObject> SaveSettingsAsync(
        JsonObject settings,
        string? webdavPassword,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "settings/save_settings",
            JsonBody(new { settings, webdavPassword }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadSettingsDocumentAsync(response, cancellationToken);
    }

    /// <summary>The real registry-backed autostart state, not the stored flag.</summary>
    public async Task<bool> GetAutostartStatusAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "settings/autostart_status",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        return bool.TryParse(text, out var flag) && flag;
    }

    /// <summary>
    /// Persist the UI language and get the applied value back. The core also
    /// applies it live, so the shell calls this after a save whose language
    /// changed rather than waiting for the next start.
    /// </summary>
    public async Task<string?> SetLanguageAsync(
        string language,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "settings/set_language",
            JsonBody(new { language }),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim().Trim('"');
        return text.Length == 0 ? null : text;
    }

    // ---- system / about ---------------------------------------------------

    /// <summary>`/system/app_info`: name, version, platform, arch from the core.</summary>
    public async Task<AppInfo> GetAppInfoAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "system/app_info",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<AppInfo>(response, cancellationToken);
    }

    /// <summary>
    /// P4-S12: the same <c>/system/app_info</c> body without parsing it, so the
    /// diagnostics package can carry the core's own JSON shape instead of a
    /// re-serialised AppInfo that would drop any field the model does not know.
    /// </summary>
    public async Task<string> GetAppInfoJsonAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "system/app_info",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>
    /// `/system/check_update` asks GitHub for the latest release, which can take
    /// far longer than 5 s, so it runs on the slow pool. A failure here is an
    /// answer in itself and is shown as the core's sentence.
    /// </summary>
    public async Task<UpdateStatus> CheckUpdateAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "system/check_update",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<UpdateStatus>(response, cancellationToken);
    }

    /// <summary>`/system/exit_ip`: the exit IP and whether it came via proxy or direct.</summary>
    public async Task<ExitIp> GetExitIpAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SlowHttp().PostAsync(
            "system/exit_ip",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadItemAsync<ExitIp>(response, cancellationToken);
    }

    /// <summary>`/elevate/app_elevated`: is this process running as administrator.</summary>
    public async Task<bool> GetAppElevatedAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(
            "elevate/app_elevated",
            new ByteArrayContent([]),
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var text = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        return bool.TryParse(text, out var flag) && flag;
    }

    /// <summary>
    /// A second pool for the two calls that outlive the ordinary budget. Kept
    /// separate rather than raising <c>_http.Timeout</c>: a fast call racing a
    /// 200-second one would otherwise inherit that budget.
    /// </summary>
    private HttpClient SlowHttp()
    {
        if (_slow is not null)
        {
            return _slow;
        }
        var handler = new HttpClientHandler { UseProxy = false };
        _slow = new HttpClient(handler)
        {
            BaseAddress = _http.BaseAddress,
            Timeout = TimeSpan.FromSeconds(200),
        };
        _slow.DefaultRequestHeaders.Add("X-Core-Token", Endpoint.Token);
        _slow.DefaultRequestHeaders.ConnectionClose = true;
        return _slow;
    }

    private static StringContent JsonBody(object payload)
        => new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    /// <summary>
    /// Read a settings document. The current core returns it flat; an older core
    /// may wrap it in `{"settings":…}`, which is accepted the same way
    /// <see cref="GetSettingsModeAsync"/> accepts both shapes.
    /// </summary>
    private static async Task<JsonObject> ReadSettingsDocumentAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var node = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
        if (node is JsonObject root)
        {
            if (root.TryGetPropertyValue("settings", out var nested) && nested is JsonObject inner)
            {
                return inner;
            }
            return root;
        }
        throw new CoreException("bad_response", "core 返回的设置不是一份对象");
    }

    private static async Task<List<T>> ReadListAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var items = await response.Content.ReadFromJsonAsync<List<T>>(JsonOptions, cancellationToken);
        return items ?? [];
    }

    private static async Task<T> ReadItemAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var item = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        if (item is null)
        {
            throw new CoreException("bad_response", "core 没有返回对象");
        }
        return item;
    }

    /// <summary>
    /// Turn a non-2xx response into the core's own message. The window shows
    /// that text verbatim: it is already the Chinese sentence the Rust side
    /// wrote, and a second wording here would be a second truth.
    /// </summary>
    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }
        string code = $"http_{(int)response.StatusCode}";
        string message = $"core 返回 HTTP {(int)response.StatusCode}";
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object)
            {
                if (error.TryGetProperty("code", out var codeValue)
                    && codeValue.ValueKind == JsonValueKind.String)
                {
                    code = codeValue.GetString() ?? code;
                }
                if (error.TryGetProperty("message", out var messageValue)
                    && messageValue.ValueKind == JsonValueKind.String)
                {
                    message = messageValue.GetString() ?? message;
                }
            }
        }
        catch (JsonException)
        {
            // A non-JSON body is a broken core; the HTTP status stays useful.
        }
        throw new CoreException(code, message);
    }

    public void Dispose()
    {
        _http.Dispose();
        // The slow pool only exists once a geo/refresh call has run, so this is
        // null on the common path.
        _slow?.Dispose();
    }
}