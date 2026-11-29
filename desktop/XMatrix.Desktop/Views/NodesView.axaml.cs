using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>Asks the host to move one node by delta rows.</summary>
public sealed record NodeMoveRequest(NodeItem Node, int Delta);

/// <summary>Asks the host to add or remove one tag on a set of node ids.</summary>
public sealed record NodeTagRequest(IReadOnlyList<string> Ids, string Tag, bool Remove);

/// <summary>Asks the host to upsert the parsed document (empty id = new node).</summary>
public sealed record NodeSaveRequest(NodeDocument Node);

public partial class NodesView : UserControl
{
    private readonly ObservableCollection<NodeItem> _visible = [];
    private IReadOnlyList<NodeItem> _source = [];
    private bool _ready;
    private bool _busy;
    private string _engineKind = "xray";
    private IReadOnlyList<string>? _pendingDelete;

    public NodesView()
    {
        InitializeComponent();

        NodeList.ItemsSource = _visible;
        SearchBox.TextChanged += (_, _) => ApplyFilter();
        _ready = true;
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler? TestAllRequested;

    public event EventHandler? ClearProbesRequested;

    public event EventHandler<NodeItem>? StartRequested;

    public event EventHandler<NodeItem>? LatencyRequested;

    public event EventHandler<NodeItem>? RealDelayRequested;

    public event EventHandler<NodeMoveRequest>? MoveRequested;

    public event EventHandler<string>? EditRequested;

    public event EventHandler<IReadOnlyList<string>>? DeleteRequested;

    public event EventHandler<NodeTagRequest>? TagRequested;

    public event EventHandler<NodeSaveRequest>? SaveRequested;

    /// <summary>Which kernel the user wants this list driven by ("xray" / "sing-box").</summary>
    public string EngineKind
    {
        get => _engineKind;
        set
        {
            _engineKind = string.Equals(value, "sing-box", StringComparison.OrdinalIgnoreCase)
                ? "sing-box"
                : "xray";
            if (_ready)
            {
                UpdateSegments();
            }
        }
    }

    public NodeItem? SelectedNode => NodeList.SelectedItem as NodeItem;

    /// <summary>Repaint from the host's collection after every read or write.</summary>
    public void Render(CoreStatus? status, IReadOnlyList<NodeItem> nodes)
    {
        _source = nodes;

        foreach (var node in nodes)
        {
            node.IsRunning = status is not null
                && (string.Equals(status.NodeId, node.Id, StringComparison.Ordinal)
                    || (!string.IsNullOrEmpty(status.NodeName)
                        && string.Equals(status.NodeName, node.Name, StringComparison.Ordinal)));
        }

        var running = status?.Running == true;
        SegXray.IsEnabled = !running;
        SegSingBox.IsEnabled = !running;

        UpdateSegments();
        ApplyFilter();
    }

    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        AddButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        TestAllButton.IsEnabled = !busy;
        ClearProbesButton.IsEnabled = !busy;
        NodeList.IsEnabled = !busy;
        FormSave.IsEnabled = !busy;
        UpdateBatchState();
    }

    public void OpenNewEditor()
    {
        FillForm(NodeDocument.NewNode());
        EditorTitle.Text = "新建节点";
        ShowEditorError(string.Empty);
        EditorLayer.IsVisible = true;
        SizeDialogs();
        FormName.Focus();
    }

    /// <summary>Opens the shared form on an existing node (needs the full document
    /// from /node/list_nodes — the list view only carries five public fields).</summary>
    public void OpenEditor(NodeDocument document)
    {
        FillForm(document);
        EditorTitle.Text = $"编辑「{document.Name}」";
        ShowEditorError(string.Empty);
        EditorLayer.IsVisible = true;
        SizeDialogs();
        FormName.Focus();
    }

    public void ShowEditorError(string message)
    {
        EditorError.Text = message;
        EditorError.IsVisible = !string.IsNullOrEmpty(message);
        FormSave.IsEnabled = !_busy;
    }

    public void CloseEditor()
    {
        EditorLayer.IsVisible = false;
        ShowEditorError(string.Empty);
    }

    public void CloseConfirm()
    {
        ConfirmLayer.IsVisible = false;
        _pendingDelete = null;
    }

    public void ShowTagError(string message)
    {
        TagError.Text = message;
        TagError.IsVisible = !string.IsNullOrEmpty(message);
        TagAdd.IsEnabled = true;
        TagRemove.IsEnabled = true;
    }

    public void CloseTagDialog()
    {
        TagLayer.IsVisible = false;
        TagError.IsVisible = false;
        TagError.Text = string.Empty;
        TagAdd.IsEnabled = true;
        TagRemove.IsEnabled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeDialogs();
    }

    private void SizeDialogs()
    {
        // A dialog taller than the window would push its buttons out of reach;
        // cap it and let the inner ScrollViewer take over (I-06 at 800 DIP wide).
        var height = Bounds.Height;
        if (height <= 0)
        {
            return;
        }

        var max = Math.Max(180, height - 32);
        EditorCard.MaxHeight = max;
        ConfirmCard.MaxHeight = max;
        TagCard.MaxHeight = max;
    }

    private void UpdateSegments()
    {
        SegXray.Classes.Set("active", _engineKind == "xray");
        SegSingBox.Classes.Set("active", _engineKind == "sing-box");
    }

    private void UpdateBatchState()
    {
        var count = _source.Count(node => node.IsSelected);
        BatchDeleteButton.IsEnabled = !_busy && count > 0;
        BatchTagButton.IsEnabled = !_busy && count > 0;
        BatchDeleteButton.Content = count > 0 ? $"删除勾选（{count}）" : "删除勾选";
        BatchTagButton.Content = count > 0 ? $"给勾选打标签（{count}）" : "给勾选打标签";
    }

    private void ApplyFilter()
    {
        if (!_ready)
        {
            return;
        }

        var selectedId = SelectedNode?.Id;
        var query = SearchBox.Text?.Trim() ?? string.Empty;
        _visible.Clear();

        foreach (var node in _source)
        {
            if (Matches(node, query))
            {
                // node-select-N follows the order on screen, so the acceptance
                // driver can address the second visible card as node-select-1.
                node.Index = _visible.Count;
                _visible.Add(node);
            }
        }

        if (selectedId is not null)
        {
            var restore = _visible.FirstOrDefault(node => node.Id == selectedId);
            if (restore is not null)
            {
                NodeList.SelectedItem = restore;
            }
        }

        EmptyState.IsVisible = _visible.Count == 0;
        UpdateBatchState();
        RefreshSummary(query);
    }

    private void RefreshSummary(string query)
    {
        var total = _source.Count;
        var checkedCount = _source.Count(node => node.IsSelected);
        var summary = total == 0
            ? "core 里还没有节点。"
            : $"共 {total} 个节点";

        if (_visible.Count != total && !string.IsNullOrEmpty(query))
        {
            summary += $"，匹配 {_visible.Count} 个";
        }

        if (checkedCount > 0)
        {
            summary += $"，勾选 {checkedCount} 个";
        }

        SummaryText.Text = summary;
    }

    private static bool Matches(NodeItem node, string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        return node.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.Address.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.ProtocolLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.Protocol.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.TransportLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.SecurityLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
            || node.TagsText.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void OnAddOpen(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        OpenNewEditor();
    }

    private void OnRefresh(object? sender, RoutedEventArgs e)
    {
        RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnTestAll(object? sender, RoutedEventArgs e)
    {
        TestAllRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnClearProbes(object? sender, RoutedEventArgs e)
    {
        ClearProbesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnEngineKind(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string kind } || SegXray.IsEnabled is false)
        {
            return;
        }

        EngineKind = kind;
    }

    private void OnDeleteSelected(object? sender, RoutedEventArgs e)
    {
        var ids = _source.Where(node => node.IsSelected).Select(node => node.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        AskDelete(ids, $"将删除勾选的 {ids.Count} 个节点。");
    }

    private void OnTagSelected(object? sender, RoutedEventArgs e)
    {
        var ids = _source.Where(node => node.IsSelected).Select(node => node.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        OpenTagDialog(ids, $"勾选的 {ids.Count} 个节点");
    }

    private void OnSelectToggled(object? sender, RoutedEventArgs e)
    {
        UpdateBatchState();
    }

    private void OnStartOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            StartRequested?.Invoke(this, node);
        }
    }

    private void OnTestOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            LatencyRequested?.Invoke(this, node);
        }
    }

    private void OnRealDelay(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            RealDelayRequested?.Invoke(this, node);
        }
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            MoveRequested?.Invoke(this, new NodeMoveRequest(node, -1));
        }
    }

    private void OnMoveDown(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            MoveRequested?.Invoke(this, new NodeMoveRequest(node, 1));
        }
    }

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            EditRequested?.Invoke(this, node.Id);
        }
    }

    private void OnTagOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            OpenTagDialog([node.Id], $"「{node.Name}」");
        }
    }

    private void OnDeleteOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            AskDelete([node.Id], $"将删除节点「{node.Name}」。");
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Selection is highlight only; batch actions follow the checkboxes.
    }

    private void AskDelete(IReadOnlyList<string> ids, string text)
    {
        _pendingDelete = ids;
        ConfirmText.Text = text;
        ConfirmLayer.IsVisible = true;
        SizeDialogs();
    }

    private void OnConfirmCancel(object? sender, RoutedEventArgs e) => CloseConfirm();

    private void OnConfirmDelete(object? sender, RoutedEventArgs e)
    {
        var ids = _pendingDelete;
        if (ids is null || ids.Count == 0)
        {
            CloseConfirm();
            return;
        }

        CloseConfirm();
        DeleteRequested?.Invoke(this, ids);
    }

    private void OpenTagDialog(IReadOnlyList<string> ids, string targets)
    {
        _pendingDelete = null;
        _pendingTagIds = ids;
        TagTargets.Text = $"作用对象：{targets}";
        TagInput.Text = string.Empty;
        TagError.Text = string.Empty;
        TagError.IsVisible = false;
        TagLayer.IsVisible = true;
        SizeDialogs();
        TagInput.Focus();
    }

    private IReadOnlyList<string>? _pendingTagIds;

    private void OnTagAdd(object? sender, RoutedEventArgs e) => SubmitTag(false);

    private void OnTagRemove(object? sender, RoutedEventArgs e) => SubmitTag(true);

    private void OnTagCancel(object? sender, RoutedEventArgs e) => CloseTagDialog();

    private void SubmitTag(bool remove)
    {
        var ids = _pendingTagIds;
        if (ids is null || ids.Count == 0)
        {
            CloseTagDialog();
            return;
        }

        var tag = TagInput.Text?.Trim() ?? string.Empty;
        if (tag.Length == 0)
        {
            ShowTagError("标签不能为空");
            return;
        }

        if (tag.StartsWith("sub:", StringComparison.Ordinal))
        {
            ShowTagError("标签不能以 sub: 开头（那是订阅自己用的）");
            return;
        }

        TagAdd.IsEnabled = false;
        TagRemove.IsEnabled = false;
        TagRequested?.Invoke(this, new NodeTagRequest(ids, tag, remove));
    }

    private void OnProtocolChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready)
        {
            ApplyProtocolVisibility();
            ApplyKindHint();
        }
    }

    private void OnTransportChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready)
        {
            ApplyTransportVisibility();
        }
    }

    private void OnSecurityChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready)
        {
            ApplySecurityVisibility();
        }
    }

    private void ApplyAllVisibility()
    {
        ApplyProtocolVisibility();
        ApplyTransportVisibility();
        ApplySecurityVisibility();
        ApplyKindHint();
    }

    private static string KindOf(ComboBox box, string fallback)
    {
        if (box.SelectedItem is ComboBoxItem { Tag: string tag } && !string.IsNullOrEmpty(tag))
        {
            return tag;
        }

        return fallback;
    }

    private void ApplyProtocolVisibility()
    {
        var kind = KindOf(FormProtocol, "Vless");
        PanelUuid.IsVisible = kind is "Vless" or "Vmess" or "Tuic";
        PanelFlow.IsVisible = kind == "Vless";
        PanelAlterId.IsVisible = kind == "Vmess";
        PanelPassword.IsVisible = kind is "Trojan" or "Shadowsocks" or "Hysteria2" or "Tuic";
        PanelMethod.IsVisible = kind == "Shadowsocks";
        PanelObfs.IsVisible = kind == "Hysteria2";
        PanelBandwidth.IsVisible = kind == "Hysteria2";
        PanelCongestion.IsVisible = kind == "Tuic";
        PanelUdpRelay.IsVisible = kind == "Tuic";
        UuidLabel.Text = kind == "Vmess" ? "uuid（VMess 的用户 ID）" : "uuid";
    }

    private void ApplyTransportVisibility()
    {
        var kind = KindOf(FormTransport, "Tcp");
        PanelWs.IsVisible = kind == "Ws";
        PanelGrpc.IsVisible = kind == "Grpc";
    }

    private void ApplySecurityVisibility()
    {
        var kind = KindOf(FormSecurity, "None");
        PanelTls.IsVisible = kind == "Tls";
        PanelReality.IsVisible = kind == "Reality";
    }

    private void ApplyKindHint()
    {
        var kind = KindOf(FormProtocol, "Vless");
        var quic = kind is "Hysteria2" or "Tuic";
        if (quic && _engineKind == "xray")
        {
            EditorKindHint.Text = "Xray 内核没有这个协议；保存后要切到 sing-box 才能启动它。";
            EditorKindHint.Classes.Set("field-error", true);
        }
        else
        {
            EditorKindHint.Text = "字段跟着协议、传输、安全变；提交后 core 会校验，不通过就把它的原话显示在这里。";
            EditorKindHint.Classes.Set("field-error", false);
        }
    }

    private void FillForm(NodeDocument document)
    {
        FormName.Text = document.Name;
        FormServer.Text = document.Server;
        FormPort.Text = document.Port > 0 ? document.Port.ToString() : string.Empty;
        SelectKind(FormProtocol, document.ProtocolKind);
        FormUuid.Text = document.Uuid;
        FormFlow.Text = document.Flow ?? string.Empty;
        FormAlterId.Text = document.AlterId.ToString();
        FormPassword.Text = document.Password ?? string.Empty;
        FormMethod.Text = document.Method ?? string.Empty;
        FormObfsPassword.Text = document.ObfsPassword ?? string.Empty;
        FormUpMbps.Text = document.UpMbps?.ToString() ?? string.Empty;
        FormDownMbps.Text = document.DownMbps?.ToString() ?? string.Empty;
        FormCongestion.Text = document.CongestionControl ?? string.Empty;
        FormUdpRelay.Text = document.UdpRelayMode ?? string.Empty;
        SelectKind(FormTransport, document.TransportKind);
        FormWsPath.Text = document.WsPath ?? string.Empty;
        FormWsHost.Text = document.WsHost ?? string.Empty;
        FormGrpcService.Text = document.GrpcServiceName ?? string.Empty;
        SelectKind(FormSecurity, document.SecurityKind);
        FormSni.Text = document.Sni ?? string.Empty;
        FormAlpn.Text = document.Alpn.Count == 0 ? string.Empty : string.Join(", ", document.Alpn);
        FormAllowInsecure.IsChecked = document.AllowInsecure;
        FormPins.Text = document.PinnedCertSha256.Count == 0
            ? string.Empty
            : string.Join(Environment.NewLine, document.PinnedCertSha256);
        FormPublicKey.Text = document.PublicKey ?? string.Empty;
        FormShortId.Text = document.ShortId ?? string.Empty;
        FormRealityServerName.Text = document.ServerName ?? string.Empty;
        FormFingerprint.Text = document.Fingerprint ?? string.Empty;
        FormSpiderX.Text = document.SpiderX ?? string.Empty;
        FormTags.Text = document.Tags.Count == 0 ? string.Empty : string.Join(", ", document.Tags);

        _editingId = document.Id;
        ApplyAllVisibility();
        ClearFieldErrors();
    }

    private string _editingId = string.Empty;

    private static void SelectKind(ComboBox box, string kind)
    {
        var index = 0;
        foreach (var item in box.Items)
        {
            if (item is ComboBoxItem { Tag: string tag }
                && string.Equals(tag, kind, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = index;
                return;
            }

            index++;
        }

        box.SelectedIndex = 0;
    }

    private void ClearFieldErrors()
    {
        foreach (var label in new[] { NameError, ServerError, PortError, UuidError, PasswordError, MethodError, PinsError })
        {
            label.Text = string.Empty;
            label.IsVisible = false;
        }
    }

    private void OnEditorCancel(object? sender, RoutedEventArgs e) => CloseEditor();

    private void OnEditorSubmit(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        ClearFieldErrors();
        EditorError.IsVisible = false;

        var name = FormName.Text?.Trim() ?? string.Empty;
        var server = FormServer.Text?.Trim() ?? string.Empty;
        var portText = FormPort.Text?.Trim() ?? string.Empty;

        var valid = true;
        if (name.Length == 0)
        {
            ShowFieldError(NameError, "节点名称不能为空");
            valid = false;
        }

        if (server.Length == 0)
        {
            ShowFieldError(ServerError, "节点服务器不能为空");
            valid = false;
        }

        if (!int.TryParse(portText, out var port) || port < 1 || port > 65535)
        {
            ShowFieldError(PortError, "节点端口必须在 1–65535 之间");
            valid = false;
        }

        var protocolKind = KindOf(FormProtocol, "Vless");
        if (protocolKind is "Vless" or "Vmess" or "Tuic"
            && string.IsNullOrWhiteSpace(FormUuid.Text))
        {
            ShowFieldError(UuidError, "uuid 不能为空");
            valid = false;
        }

        if (protocolKind is "Trojan" or "Shadowsocks" or "Hysteria2" or "Tuic"
            && string.IsNullOrEmpty(FormPassword.Text))
        {
            ShowFieldError(PasswordError, "密码不能为空");
            valid = false;
        }

        if (protocolKind == "Shadowsocks" && string.IsNullOrWhiteSpace(FormMethod.Text))
        {
            ShowFieldError(MethodError, "加密方式不能为空");
            valid = false;
        }

        var pins = SplitLines(FormPins.Text);
        foreach (var pin in pins)
        {
            if (!IsHex64(pin))
            {
                ShowFieldError(PinsError, $"证书指纹必须是 64 位十六进制：{pin}");
                valid = false;
                break;
            }
        }

        if (!valid)
        {
            return;
        }

        var alterId = 0;
        if (protocolKind == "Vmess"
            && (!int.TryParse(FormAlterId.Text?.Trim(), out alterId) || alterId is < 0 or > 65535))
        {
            ShowEditorError("alter_id 必须是 0–65535 的数字");
            return;
        }

        var document = new NodeDocument
        {
            Id = _editingId,
            Name = name,
            Server = server,
            Port = port,
            ProtocolKind = protocolKind,
            Uuid = FormUuid.Text?.Trim() ?? string.Empty,
            Flow = Empty(FormFlow.Text),
            AlterId = alterId,
            Password = protocolKind is "Vless" or "Vmess" ? string.Empty : FormPassword.Text ?? string.Empty,
            Method = Text(FormMethod.Text),
            ObfsPassword = Empty(FormObfsPassword.Text),
            UpMbps = ParseMb(FormUpMbps.Text),
            DownMbps = ParseMb(FormDownMbps.Text),
            CongestionControl = Empty(FormCongestion.Text),
            UdpRelayMode = Empty(FormUdpRelay.Text),
            TransportKind = KindOf(FormTransport, "Tcp"),
            WsPath = Text(FormWsPath.Text),
            WsHost = Empty(FormWsHost.Text),
            GrpcServiceName = Text(FormGrpcService.Text),
            SecurityKind = KindOf(FormSecurity, "None"),
            Sni = Empty(FormSni.Text),
            Alpn = SplitList(FormAlpn.Text),
            AllowInsecure = FormAllowInsecure.IsChecked == true,
            PinnedCertSha256 = pins,
            PublicKey = Text(FormPublicKey.Text),
            ShortId = Text(FormShortId.Text),
            ServerName = Text(FormRealityServerName.Text),
            Fingerprint = Text(FormFingerprint.Text),
            SpiderX = Text(FormSpiderX.Text),
            Tags = SplitList(FormTags.Text),
        };

        FormSave.IsEnabled = false;
        SaveRequested?.Invoke(this, new NodeSaveRequest(document));
    }

    private static void ShowFieldError(TextBlock? label, string message)
    {
        // A field-level message wins over the shared banner: it points at the box
        // that has to change.
        if (label is null)
        {
            return;
        }

        label.Text = message;
        label.IsVisible = true;
    }

    private static string? Empty(string? text)
        => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string Text(string? text)
        => string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();

    private static int? ParseMb(string? text)
        => int.TryParse(text?.Trim(), out var value) && value > 0 ? value : null;

    private static List<string> SplitList(string? text)
        => string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(item => item.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();

    private static List<string> SplitLines(string? text)
        => string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

    private static bool IsHex64(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!Uri.IsHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}