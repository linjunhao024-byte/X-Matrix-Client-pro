using System.Text.Json;

namespace XMatrix.Desktop.Models;

/// <summary>
/// The answer of `/sysproxy/system_proxy_status` (Rust `SystemProxyStatus`).
/// `active` is "we hold what we wrote", `enabled` is "Windows routes through a
/// proxy right now", `pacUrl` is the auto-config URL that is actually set. The
/// settings page shows all three instead of guessing from the saved checkbox:
/// another client (V2RayN) can own the registry while our own flag is off.
/// </summary>
public sealed record SystemProxyInfo(
    bool Active,
    bool Enabled,
    string Server,
    bool SnapshotPresent,
    string? PacUrl)
{
    public static SystemProxyInfo FromJson(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new SystemProxyInfo(false, false, string.Empty, false, null);
        }
        bool active = root.TryGetProperty("active", out var activeValue)
                      && activeValue.ValueKind == JsonValueKind.True;
        bool enabled = root.TryGetProperty("enabled", out var enabledValue)
                       && enabledValue.ValueKind == JsonValueKind.True;
        bool snapshot = root.TryGetProperty("snapshot_present", out var snapshotValue)
                        && snapshotValue.ValueKind == JsonValueKind.True;
        string server = ReadText(root, "server");
        string? pacUrl = root.TryGetProperty("pac_url", out var pacValue)
                         && pacValue.ValueKind == JsonValueKind.String
            ? pacValue.GetString()
            : null;
        return new SystemProxyInfo(active, enabled, server, snapshot, pacUrl);
    }

    private static string ReadText(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}