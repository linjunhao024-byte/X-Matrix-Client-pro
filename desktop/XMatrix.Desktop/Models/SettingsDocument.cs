using System.Text.Json.Nodes;

namespace XMatrix.Desktop.Models;

/// <summary>
/// The settings document the core stores and the defaults it starts from.
///
/// Field names, types and default values are copied from
/// `src-tauri/src/domain/settings.rs` (`#[serde(default)]` on every field plus
/// `impl Default for Settings`); the bypass list is
/// `src-tauri/src/sysproxy/mod.rs` `DEFAULT_BYPASS` and the four chords are
/// `src-tauri/src/hotkeys.rs`. The core is the only truth: this file exists so
/// 「恢复默认」 can refill the form without asking the core to blank anything,
/// and so the save payload keeps every field the page does not edit.
/// </summary>
public static class SettingsDocument
{
    /// <summary>`DEFAULT_BYPASS` from src-tauri/src/sysproxy/mod.rs.</summary>
    public const string DefaultBypass =
        "localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;"
        + "172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;"
        + "172.30.*;172.31.*;192.168.*;<local>";

    /// <summary>Default chord list from src-tauri/src/hotkeys.rs:70-73.</summary>
    public const string DefaultHotkeyToggle = "Ctrl+Shift+X";

    public const string DefaultHotkeyWindow = "Ctrl+Shift+W";

    public const string DefaultHotkeyMode = "Ctrl+Shift+M";

    public const string DefaultHotkeyTestAll = "Ctrl+Shift+T";

    /// <summary>
    /// A full settings document at the core's defaults, including the fields a
    /// user does not edit here (`mode`, `last_node_id`, `last_engine`) so a
    /// payload built from it stays a complete document.
    /// </summary>
    public static JsonObject Defaults() => new()
    {
        ["mixed_port"] = 7890,
        ["http_port"] = 0,
        ["socks_port"] = 0,
        ["api_port"] = 9090,
        ["allow_lan"] = false,
        ["mode"] = "rule",
        ["system_proxy"] = false,
        ["pac_enabled"] = false,
        ["auto_start"] = false,
        ["language"] = "zh",
        ["auto_connect"] = false,
        ["last_node_id"] = null,
        ["last_engine"] = null,
        ["xray_binary"] = string.Empty,
        ["singbox_binary"] = string.Empty,
        ["log_level"] = "warn",
        ["auto_test_minutes"] = 0,
        ["test_timeout_ms"] = 3000,
        ["test_concurrency"] = 2,
        ["test_on_start"] = false,
        ["webdav_url"] = string.Empty,
        ["webdav_username"] = string.Empty,
        ["webdav_via_proxy"] = false,
        ["proxy_bypass"] = DefaultBypass,
        ["test_url"] = "http://www.gstatic.com/generate_204",
        ["subscription_user_agent"] = string.Empty,
        ["subscription_via_proxy"] = false,
        ["dns_servers"] = string.Empty,
        ["mux_enabled"] = false,
        ["mux_concurrency"] = 8,
        ["fragment_enabled"] = false,
        ["fragment_length"] = "100-200",
        ["fragment_interval"] = "10-20",
        ["start_minimized"] = false,
        ["close_to_tray"] = true,
        ["prompt_elevation"] = true,
        ["lite_mode"] = false,
        ["tun_enabled"] = false,
        ["tun_stack"] = "mixed",
        ["hotkey_toggle"] = DefaultHotkeyToggle,
        ["hotkey_window"] = DefaultHotkeyWindow,
        ["hotkey_mode"] = DefaultHotkeyMode,
        ["hotkey_test_all"] = DefaultHotkeyTestAll,
    };

    public static string Str(JsonObject document, string key, string fallback)
        => document.TryGetPropertyValue(key, out var node)
            && node is JsonValue value
            && value.TryGetValue<string>(out var text)
                ? text
                : fallback;

    public static bool Flag(JsonObject document, string key, bool fallback)
        => document.TryGetPropertyValue(key, out var node)
            && node is JsonValue value
            && value.TryGetValue<bool>(out var flag)
                ? flag
                : fallback;

    public static int Int(JsonObject document, string key, int fallback)
        => document.TryGetPropertyValue(key, out var node)
            && node is JsonValue value
            && value.TryGetValue<int>(out var number)
                ? number
                : fallback;
}
