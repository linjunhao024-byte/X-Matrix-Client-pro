using System.Text.Json.Serialization;

namespace XMatrix.Desktop.Models;

/// <summary>
/// Answer of <c>POST /kernel/kernel_check</c>: what upstream publishes and what
/// this machine has. Mirrors <c>KernelRelease</c> in
/// src-tauri/src/services/kernel.rs field for field. <see cref="Current"/> is
/// null when there is no installed binary to ask — "not installed yet" is a
/// state the card must be able to show, not an error. <see cref="Note"/> is the
/// core's own sentence (e.g. "订阅设置为走代理，但内核没有运行，这一次是直连拉的")
/// and is shown exactly as written.
/// </summary>
public sealed class KernelRelease
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    /// <summary>Upstream tag as published, e.g. <c>v26.11.9</c>.</summary>
    [JsonPropertyName("tag")]
    public string Tag { get; set; } = string.Empty;

    /// <summary>The tag without its <c>v</c> — the spelling the card compares.</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    /// <summary>Archive size in bytes; <c>f64</c> because specta cannot carry u64.</summary>
    [JsonPropertyName("bytes")]
    public double Bytes { get; set; }

    [JsonPropertyName("current")]
    public string? Current { get; set; }

    [JsonPropertyName("note")]
    public string? Note { get; set; }
}

/// <summary>
/// Answer of <c>POST /kernel/kernel_install</c>: the outcome of one update,
/// one field per question the card asks. Mirrors <c>KernelUpdate</c> in
/// src-tauri/src/services/kernel.rs. <see cref="Verified"/> is true only when an
/// upstream sha256 was fetched and matched; no digest means false, never
/// "the file looked fine". <see cref="Replaced"/> is whether there was a
/// previous binary to move aside as <c>.old</c>.
/// </summary>
public sealed class KernelUpdate
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("bytes")]
    public double Bytes { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("verified")]
    public bool Verified { get; set; }

    [JsonPropertyName("replaced")]
    public bool Replaced { get; set; }

    [JsonPropertyName("restarted")]
    public bool Restarted { get; set; }

    [JsonPropertyName("note")]
    public string? Note { get; set; }
}

/// <summary>
/// Answer of <c>POST /service/service_state</c> (and of install/uninstall).
/// Mirrors <c>ServiceState</c> in src-tauri/src/services/service.rs. The pid
/// already lives inside <see cref="Detail"/> where it belongs — one sentence,
/// not a separate value the card has to format.
/// </summary>
public sealed class ServiceState
{
    [JsonPropertyName("installed")]
    public bool Installed { get; set; }

    [JsonPropertyName("running")]
    public bool Running { get; set; }

    [JsonPropertyName("engines_dir")]
    public string? EnginesDir { get; set; }

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;
}
