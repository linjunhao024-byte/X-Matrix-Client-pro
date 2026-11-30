using System.ComponentModel;
using System.Runtime.CompilerServices;
using XMatrix.Desktop.Services;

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
    private string _securityLabel = Loc.T("nodes.security.none");

    public string Id
    {
        get => _id;
        set
        {
            if (SetField(ref _id, value))
            {
                // Every per-card UIA id is derived from Id, so all of them have to be
                // re-announced when Id changes; a recycled container otherwise keeps
                // showing the previous row's id (P3 §83 / J2 I-12).
                OnPropertyChanged(nameof(LinkAutomationId));
                OnPropertyChanged(nameof(QrAutomationId));
                OnPropertyChanged(nameof(TcpAutomationId));
                OnPropertyChanged(nameof(RealAutomationId));
                OnPropertyChanged(nameof(OfflineAutomationId));
                OnPropertyChanged(nameof(SelectAutomationId));
                OnPropertyChanged(nameof(StartAutomationId));
                OnPropertyChanged(nameof(MoveUpAutomationId));
                OnPropertyChanged(nameof(MoveDownAutomationId));
                OnPropertyChanged(nameof(EditAutomationId));
                OnPropertyChanged(nameof(TagAutomationId));
                OnPropertyChanged(nameof(DeleteAutomationId));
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

    /// <summary>Position in the filtered list. UIA ids use Id (the primary key), not this.</summary>
    public int Index
    {
        get => _index;
        set => SetField(ref _index, value);
    }

    /// <summary>
    /// UIA id for the card's checkbox. Derived from Id, not Index: J2 I-12 asks for the
    /// row's primary key, and an index changes whenever the filter renumbers the list.
    /// </summary>
    public string SelectAutomationId => $"node-select-{Id}";

    /// <summary>
    /// Per-card ids for the two export buttons. Duplicate AutomationIds inside an
    /// ItemsControl collapse to a single element in the UIA tree, so these carry
    /// the node id instead of a constant.
    /// </summary>
    public string LinkAutomationId => $"node-link-{Id}";

    public string QrAutomationId => $"node-qr-{Id}";

    /// <summary>
    /// The latency button ids, one id each. Same reason as the export pair:
    /// a constant id inside an ItemsControl collapses to a single UIA element,
    /// so three nodes would look like one button (P3 §83). The TCP button is the
    /// Loc.T("nodes.delayTcp") probe, so its id is node-speed-&lt;id&gt; per J2 I-12.
    /// </summary>
    public string TcpAutomationId => $"node-speed-{Id}";

    public string RealAutomationId => $"node-real-{Id}";

    public string OfflineAutomationId => $"node-offline-{Id}";

    /// <summary>Card actions that used to carry constant ids (J2 I-12).</summary>
    public string StartAutomationId => $"node-start-{Id}";

    public string MoveUpAutomationId => $"node-move-up-{Id}";

    public string MoveDownAutomationId => $"node-move-down-{Id}";

    public string EditAutomationId => $"node-edit-{Id}";

    public string TagAutomationId => $"node-tag-{Id}";

    public string DeleteAutomationId => $"node-delete-{Id}";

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

    /// <summary>
    /// Which probe produced the last number: "tcp" for the handshake,
    /// "real" for <c>engine/node_delay</c> through the running kernel, "offline"
    /// for <c>node/node_delay_offline</c>'s throwaway kernel. The badge says one
    /// of the three so a card can never show a number without saying where it
    /// came from.
    /// </summary>
    public string LatencyKind
    {
        get => _latencyKind;
        set
        {
            if (SetField(ref _latencyKind, value))
            {
                // The prefix in the badge changes with the kind, so the text has
                // to repaint even when the number itself is the same.
                OnPropertyChanged(nameof(LatencyText));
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
        ? Loc.T("home.speed.testing")
        : LatencyError is not null
            ? Loc.T("nodes.probe.miss")
            : LatencyMs is int ms
                ? _latencyKind switch
                {
                    "tcp" => $"TCP {ms} ms",
                    // Both real-delay probes are real delay; the tooltip says
                    // which kernel produced it (the running one or a throwaway),
                    // because the core files them under the same ProbeKind::Real.
                    "real" or "offline" => Loc.F("nodes.latency.realShort", ms),
                    _ => $"{ms} ms",
                }
                : Loc.T("nodes.latency.none");

    /// <summary>Vue thresholds: ≤200 good, ≤400 mid, otherwise bad.</summary>
    public bool IsLatencyGood => !IsProbing && LatencyError is null && LatencyMs is <= 200;

    public bool IsLatencyMid => !IsProbing && LatencyError is null && LatencyMs is > 200 and <= 400;

    public bool IsLatencyBad =>
        !IsProbing && (LatencyError is not null || LatencyMs is > 400);

    public string LatencyDetail =>
        LatencyError ?? (LatencyMs is int ms
            ? _latencyKind switch
            {
                "tcp" => Loc.F("nodes.latency.tcpDetail", ms),
                "real" => Loc.F("nodes.latency.realDetail", ms),
                "offline" => Loc.F("nodes.latency.offlineDetail", ms),
                _ => $"{ms} ms",
            }
            : Loc.T("nodes.latency.never"));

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