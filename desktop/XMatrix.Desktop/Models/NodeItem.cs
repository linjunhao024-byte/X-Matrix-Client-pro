using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace XMatrix.Desktop.Models;

/// <summary>
/// One card's worth of a node. The five public fields come from `GET /nodes`
/// (no uuid, no password); tags / transport / security are filled from
/// `POST /node/list_nodes` because that is the only route that carries them.
/// Display strings are computed here so the XAML stays free of formatting.
///
/// This is a class rather than a record because latency arrives after the list
/// is already on screen: the card has to repaint when a probe returns without
/// rebuilding the whole item list (which would drop selection and scroll).
/// </summary>
public sealed class NodeItem : INotifyPropertyChanged
{

    /// <summary>
    /// UIA reads a container's name from ToString() when no AutomationProperties.Name
    /// is set, which showed up as "XMatrix.Desktop.Models.NodeItem" in the tree.
    /// </summary>
    public override string ToString() => Name;
    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _protocol = string.Empty;
    private string _host = string.Empty;
    private int _port;
    private int? _latencyMs;
    private string? _latencyError;
    private string _latencyKind = "tcp";
    private bool _isProbing;
    private bool _isRunning;
    private bool _isSelected;
    private int _index;
    private string _tagsText = string.Empty;
    private string _transportLabel = "TCP";
    private string _securityLabel = "无 TLS";

    public string Id
    {
        get => _id;
        set
        {
            if (SetField(ref _id, value))
            {
                OnPropertyChanged(nameof(LinkAutomationId));
                OnPropertyChanged(nameof(QrAutomationId));
            }
        }
    }

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public string Protocol
    {
        get => _protocol;
        set => SetField(ref _protocol, value);
    }

    public string Host
    {
        get => _host;
        set => SetField(ref _host, value);
    }

    public int Port
    {
        get => _port;
        set
        {
            if (SetField(ref _port, value))
            {
                OnPropertyChanged(nameof(Address));
            }
        }
    }

    /// <summary>"vless" → "VLESS": the protocol labels the rest of the app uses.</summary>
    public string ProtocolLabel => string.IsNullOrEmpty(Protocol) ? "—" : Protocol.ToUpperInvariant();

    public string Address => string.IsNullOrEmpty(Host) ? "—" : $"{Host}:{Port}";

    /// <summary>"TCP · TLS" — transport and security in one muted line.</summary>
    public string LayersText => $"{TransportLabel} · {SecurityLabel}";

    public string TransportLabel
    {
        get => _transportLabel;
        set
        {
            if (SetField(ref _transportLabel, value))
            {
                OnPropertyChanged(nameof(LayersText));
            }
        }
    }

    public string SecurityLabel
    {
        get => _securityLabel;
        set
        {
            if (SetField(ref _securityLabel, value))
            {
                OnPropertyChanged(nameof(LayersText));
            }
        }
    }

    /// <summary>"s2tag · home" — empty when the node carries no user tag.</summary>
    public string TagsText
    {
        get => _tagsText;
        set
        {
            if (SetField(ref _tagsText, value))
            {
                OnPropertyChanged(nameof(HasTags));
            }
        }
    }

    public bool HasTags => _tagsText.Length > 0;

    /// <summary>Checked in the card, drives the batch delete / batch tag buttons.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetField(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(SelectedBadgeVisible));
            }
        }
    }

    public bool SelectedBadgeVisible => IsSelected;

    /// <summary>Position in the filtered list; only used to build node-select-N.</summary>
    public int Index
    {
        get => _index;
        set
        {
            if (SetField(ref _index, value))
            {
                OnPropertyChanged(nameof(SelectAutomationId));
            }
        }
    }

    public string SelectAutomationId => $"node-select-{Index}";

    /// <summary>
    /// Per-card ids for the two export buttons. Duplicate AutomationIds inside an
    /// ItemsControl collapse to a single element in the UIA tree, so these carry
    /// the node id instead of a constant.
    /// </summary>
    public string LinkAutomationId => $"node-link-{Id}";

    public string QrAutomationId => $"node-qr-{Id}";

    /// <summary>Round-trip latency in milliseconds, null until a probe succeeds.</summary>
    public int? LatencyMs
    {
        get => _latencyMs;
        set
        {
            if (SetField(ref _latencyMs, value))
            {
                OnLatencyChanged();
            }
        }
    }

    /// <summary>The core's own sentence when a probe could not produce a number.</summary>
    public string? LatencyError
    {
        get => _latencyError;
        set
        {
            if (SetField(ref _latencyError, value))
            {
                OnLatencyChanged();
            }
        }
    }

    /// <summary>"tcp" for the handshake probe, "real" for the throwaway-kernel one.</summary>
    public string LatencyKind
    {
        get => _latencyKind;
        set
        {
            if (SetField(ref _latencyKind, value))
            {
                OnPropertyChanged(nameof(LatencyDetail));
            }
        }
    }

    public bool IsProbing
    {
        get => _isProbing;
        set
        {
            if (SetField(ref _isProbing, value))
            {
                OnLatencyChanged();
                OnPropertyChanged(nameof(CanProbe));
            }
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetField(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(CanStart));
                OnPropertyChanged(nameof(RunningBadgeVisible));
            }
        }
    }

    public bool CanStart => !IsRunning;

    public bool CanProbe => !IsProbing;

    public bool RunningBadgeVisible => IsRunning;

    public string LatencyText => IsProbing
        ? "测速中…"
        : LatencyError is not null
            ? "测不到"
            : LatencyMs is int ms
                ? _latencyKind == "real" ? $"真实 {ms} ms" : $"{ms} ms"
                : "未测速";

    /// <summary>Vue thresholds: ≤200 good, ≤400 mid, otherwise bad.</summary>
    public bool IsLatencyGood => !IsProbing && LatencyError is null && LatencyMs is <= 200;

    public bool IsLatencyMid => !IsProbing && LatencyError is null && LatencyMs is > 200 and <= 400;

    public bool IsLatencyBad =>
        !IsProbing && (LatencyError is not null || LatencyMs is > 400);

    public string LatencyDetail =>
        LatencyError ?? (LatencyMs is int ms
            ? _latencyKind == "real"
                ? $"真实延迟 {ms} ms（起临时内核经节点实测）"
                : $"TCP 握手 {ms} ms（core 实测）"
            : "还没有测过");

    public void CopyFrom(NodeItem other)
    {
        Name = other.Name;
        Protocol = other.Protocol;
        Host = other.Host;
        Port = other.Port;
        TagsText = other.TagsText;
        TransportLabel = other.TransportLabel;
        SecurityLabel = other.SecurityLabel;
    }

    private void OnLatencyChanged()
    {
        OnPropertyChanged(nameof(LatencyText));
        OnPropertyChanged(nameof(IsLatencyGood));
        OnPropertyChanged(nameof(IsLatencyMid));
        OnPropertyChanged(nameof(IsLatencyBad));
        OnPropertyChanged(nameof(LatencyDetail));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        OnPropertyChanged(property);
        return true;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string? property)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}