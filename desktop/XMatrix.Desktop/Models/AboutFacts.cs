using System.Text.Json.Serialization;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of `POST /system/app_info`. The core builds this from its own
/// compile-time constants (`CARGO_PKG_VERSION`, `std::env::consts`), so the
/// version shown is the version of the core the shell is actually talking to.
/// </summary>
public sealed class AppInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("platform")]
    public string Platform { get; set; } = string.Empty;

    [JsonPropertyName("arch")]
    public string Arch { get; set; } = string.Empty;

    public string PlatformText => Platform switch
    {
        "windows" => "Windows",
        "macos" => "macOS",
        "linux" => "Linux",
        _ => string.IsNullOrEmpty(Platform) ? "—" : Platform,
    };

    public string ArchText => string.IsNullOrEmpty(Arch) ? "—" : Arch;
}

/// <summary>One row of `POST /system/check_update`.</summary>
public sealed class UpdateStatus
{
    [JsonPropertyName("current")]
    public string Current { get; set; } = string.Empty;

    [JsonPropertyName("latest")]
    public string Latest { get; set; } = string.Empty;

    [JsonPropertyName("has_update")]
    public bool HasUpdate { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("notes")]
    public string? Notes { get; set; }
}

/// <summary>One row of `POST /system/exit_ip`. `via` is `proxy` or `direct`.</summary>
public sealed class ExitIp
{
    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    [JsonPropertyName("via")]
    public string Via { get; set; } = string.Empty;

    public string ViaText => Via switch
    {
        "proxy" => Loc.T("home.exitIp.proxy"),
        "direct" => Loc.T("settings.mode.direct"),
        _ => string.IsNullOrEmpty(Via) ? "—" : Via,
    };
}

/// <summary>
/// A row of the About page's capability table. `Supported` drives the badge
/// colour; everything in §64 of docs/ACCEPTANCE.md is supported, with the
/// caveats carried in <see cref="Note"/> instead of being downgraded to a
/// "not implemented" badge.
/// </summary>
public sealed class CapabilityRow(string label, string note, bool supported = true)
{
    public string Label { get; } = label;

    public string Note { get; } = note;

    public bool Supported { get; } = supported;

    public string BadgeText => Supported ? Loc.T("about.caps.supported") : Loc.T("about.caps.unsupported");
}
