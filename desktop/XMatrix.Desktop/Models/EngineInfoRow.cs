using System.ComponentModel;
using System.Runtime.CompilerServices;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One row of the settings page's engine block: what
/// <c>POST /engine/engine_binaries</c> said about one kernel, plus whatever
/// <c>xray version</c> / <c>sing-box version</c> printed.
///
/// The core's <c>EngineBinary</c> has four fields — kind, name, path, present —
/// and no execute-bit flag, so this row says 文件在 / 文件不在 and never claims
/// 可执行; the panel's hint says why. A version is a second round trip that
/// spawns the binary for its own <c>version</c> line, so it arrives after the
/// path does and this row notifies.
/// </summary>
public sealed class EngineInfoRow : INotifyPropertyChanged
{
    private string _version = Loc.T("about.engine.versionPending");

    public EngineInfoRow(string kind, string binaryName, string path, bool present)
    {
        Kind = kind;
        KindLabel = kind switch
        {
            "sing-box" => "sing-box",
            "xray" => "Xray",
            _ => kind,
        };
        BinaryName = binaryName;
        Path = path;
        Present = present;
    }

    /// <summary>The serde spelling, exactly what the core expects back ("xray", "sing-box").</summary>
    public string Kind { get; }

    public string KindLabel { get; }

    /// <summary>The engine's own binary name ("xray.exe"), never the user's rename.</summary>
    public string BinaryName { get; }

    /// <summary>The effective path the next start will use, as the core reported it.</summary>
    public string Path { get; }

    public bool Present { get; }

    public string PresentText => Present ? Loc.T("about.engine.filePresent") : Loc.T("about.engine.fileMissing");

    /// <summary>
    /// The binary's self-report, or the core's refusal verbatim (a missing file
    /// says 找不到…内核文件). Never Loc.T("settings.autostartUnknown"): an unanswered version says so.
    /// </summary>
    public string Version
    {
        get => _version;
        set
        {
            if (_version == value)
            {
                return;
            }
            _version = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}