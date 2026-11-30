using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>Asks the host to move one node by delta rows.</summary>
public sealed record NodeMoveRequest(NodeItem Node, int Delta);

/// <summary>Asks the host to add or remove one tag on a set of node ids.</summary>
public sealed record NodeTagRequest(IReadOnlyList<string> Ids, string Tag, bool Remove);

/// <summary>Asks the host to upsert the parsed document (empty id = new node).</summary>
public sealed record NodeSaveRequest(NodeDocument Node);

/// <summary>Asks the host to parse the import text without writing anything.</summary>
public sealed record NodeImportPreviewRequest(string Text);

/// <summary>Asks the host to import the text for real.</summary>
public sealed record NodeImportRequest(string Text);

public partial class NodesView : UserControl
{
    private readonly ObservableCollection<NodeItem> _visible = [];
    private IReadOnlyList<NodeItem> _source = [];
    private bool _ready;
    private bool _busy;
    private string _engineKind = "xray";
    private IReadOnlyList<string>? _pendingDelete;

    // The last successful preview of ImportText. Confirm is only allowed while
    // this describes exactly the text in the box; any edit drops it.
    private ImportPreviewResult? _importPreview;

    // The QR painter inside QrHost; created once and reused so repeated opens
    // do not stack child controls.
    private QrMatrixView? _qrView;

    // The link the QR dialog is currently showing, for its Copy button.
    private string _qrLink = string.Empty;

    public NodesView()
    {
        InitializeComponent();

        NodeList.ItemsSource = _visible;
        SearchBox.TextChanged += (_, _) => ApplyFilter();
        ImportText.TextChanged += OnImportTextChanged;
        _ready = true;
    }

    public event EventHandler? RefreshRequested;

    public event EventHandler? TestAllRequested;

    public event EventHandler? ClearProbesRequested;

    public event EventHandler<NodeItem>? StartRequested;

    public event EventHandler<NodeItem>? LatencyRequested;

    public event EventHandler<NodeItem>? RealDelayRequested;

    /// <summary>
    /// The throwaway-kernel probe (<c>/node/node_delay_offline</c>): slow, but it
    /// does not need the real kernel to be running.
    /// </summary>
    public event EventHandler<NodeItem>? OfflineDelayRequested;

    public event EventHandler<NodeMoveRequest>? MoveRequested;

    public event EventHandler<string>? EditRequested;

    public event EventHandler<IReadOnlyList<string>>? DeleteRequested;

    public event EventHandler<NodeTagRequest>? TagRequested;

    public event EventHandler<NodeSaveRequest>? SaveRequested;

    public event EventHandler<NodeImportPreviewRequest>? ImportPreviewRequested;

    public event EventHandler<NodeImportRequest>? ImportRequested;

    /// <summary>Export links for an explicit set of ids (single row or checked selection).</summary>
    public event EventHandler<IReadOnlyList<string>>? ExportLinksRequested;

    /// <summary>Export the one node's link for display in the read-only link dialog.</summary>
    public event EventHandler<NodeItem>? LinkRequested;

    /// <summary>Export the one node's link for display as a QR code.</summary>
    public event EventHandler<NodeItem>? QrRequested;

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
        // The import dialog's controls follow the same lock, but confirm also
        // needs a live preview of the current text.
        ImportText.IsEnabled = !busy;
        ImportPaste.IsEnabled = !busy;
        ImportFile.IsEnabled = !busy;
        ImportPreviewButton.IsEnabled = !busy;
        ImportCancelButton.IsEnabled = !busy;
        ImportConfirmButton.IsEnabled = !busy && _importPreview is { Nodes.Count: > 0 };
        UpdateBatchState();
    }

    public void OpenNewEditor()
    {
        FillForm(NodeDocument.NewNode());
        EditorTitle.Text = Loc.T("nodes.toolbar.new");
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
        EditorTitle.Text = Loc.F("groups.titleEdit", document.Name);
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

    public void OpenImport()
    {
        ImportText.Text = string.Empty;
        _importPreview = null;
        ImportPreviewBox.IsVisible = false;
        ImportPreviewText.Text = string.Empty;
        ImportError.Text = string.Empty;
        ImportError.IsVisible = false;
        ImportConfirmButton.IsEnabled = false;
        ImportLayer.IsVisible = true;
        SizeDialogs();
        ImportText.Focus();
    }

    public void CloseImport()
    {
        ImportLayer.IsVisible = false;
        _importPreview = null;
        ImportText.Text = string.Empty;
        ImportPreviewBox.IsVisible = false;
        ImportPreviewText.Text = string.Empty;
        ImportError.Text = string.Empty;
        ImportError.IsVisible = false;
        ImportConfirmButton.IsEnabled = false;
    }

    /// <summary>
    /// Shows the exported links (one per line) in the read-only dialog. The count
    /// announced after a copy is derived from the number of non-empty lines.
    /// </summary>
    public void OpenLinkDialog(string links)
    {
        LinkText.Text = links;
        LinkError.Text = string.Empty;
        LinkError.IsVisible = false;
        LinkInfo.Text = string.Empty;
        LinkInfo.IsVisible = false;
        LinkLayer.IsVisible = true;
        SizeDialogs();
    }

    /// <summary>Failure path: the core's sentence goes in verbatim, no links shown.</summary>
    public void ShowLinkError(string message)
    {
        LinkText.Text = string.Empty;
        LinkInfo.Text = string.Empty;
        LinkInfo.IsVisible = false;
        LinkError.Text = message;
        LinkError.IsVisible = !string.IsNullOrEmpty(message);
        LinkLayer.IsVisible = true;
        SizeDialogs();
    }

    public void CloseLinkDialog()
    {
        LinkLayer.IsVisible = false;
        LinkText.Text = string.Empty;
        LinkError.Text = string.Empty;
        LinkError.IsVisible = false;
        LinkInfo.Text = string.Empty;
        LinkInfo.IsVisible = false;
    }

    /// <summary>
    /// Encodes one share link and shows it. Called only on success — a failure in
    /// the core is surfaced through <see cref="ShowLinkError"/> instead, so no code
    /// is ever painted for a link that could not be produced.
    /// </summary>
    public void OpenQrDialog(string link)
    {
        QrCode.QrMatrix matrix;
        try
        {
            matrix = QrCode.Encode(link);
        }
        catch (Exception error)
        {
            // Deterministic encoder; a throw means the text overflowed a version-40
            // symbol, which the core never hands us for a single node.
            ShowQrError(error.Message);
            return;
        }

        _qrLink = link;
        QrLinkText.Text = link;
        QrError.Text = string.Empty;
        QrError.IsVisible = false;

        _qrView ??= new QrMatrixView();
        // At least 180px, at most 360px, roughly half the window height — so the
        // code grows on a big window but never shrinks below scannable size.
        var side = Math.Max(180, Math.Min(360, (TopLevel.GetTopLevel(this)?.Bounds.Height ?? 600) * 0.5));
        _qrView.Width = side;
        _qrView.Height = side;
        _qrView.SetMatrix(matrix.Modules, matrix.Size);
        QrHost.Child = _qrView;
        QrHost.IsVisible = true;

        QrLayer.IsVisible = true;
        SizeDialogs();
    }

    /// <summary>
    /// Failure path for a QR request: the core's sentence belongs in the QR card,
    /// not in the share-link card — a user who clicked 二维码 must not be shown a
    /// different dialog.
    /// </summary>
    public void ShowQrError(string message)
    {
        _qrLink = string.Empty;
        QrLinkText.Text = string.Empty;
        QrHost.Child = null;
        QrHost.IsVisible = false;
        QrError.Text = message;
        QrError.IsVisible = !string.IsNullOrEmpty(message);
        QrLayer.IsVisible = true;
        SizeDialogs();
    }

    public void CloseQrDialog()
    {
        QrLayer.IsVisible = false;
        QrHost.IsVisible = false;
        QrHost.Child = null;
        QrLinkText.Text = string.Empty;
        QrError.Text = string.Empty;
        QrError.IsVisible = false;
        _qrLink = string.Empty;
    }

    /// <summary>
    /// Paint the four-line preview the core returned. <c>null</c> clears it.
    /// A zero-node answer is valid but not writable: the box says the core
    /// parsed nothing, and confirm stays disabled so a stray click writes
    /// nothing (P4S3 criterion 6).
    /// </summary>
    public void ShowImportPreview(ImportPreviewResult? preview)
    {
        _importPreview = preview;
        if (preview is null)
        {
            ImportPreviewBox.IsVisible = false;
            ImportPreviewText.Text = string.Empty;
            ImportConfirmButton.IsEnabled = false;
            return;
        }

        var lines = new List<string>
        {
            preview.Nodes.Count == 0 ? Loc.T("nodes.import.none") : Loc.F("nodes.import.preview.ok", preview.Nodes.Count),
        };

        if (preview.Skipped.Count > 0)
        {
            lines.Add(Loc.F("nodes.import.preview.skipped", preview.Skipped.Count));
            lines.AddRange(preview.Skipped.Select(line => $"  · {line}"));
        }
        else
        {
            lines.Add(Loc.T("nodes.import.preview.skippedZero"));
        }

        if (preview.Groups.Count > 0)
        {
            lines.Add(Loc.F("nodes.import.preview.groups", preview.Groups.Count));
            lines.AddRange(preview.Groups.Select(name => $"  · {name}"));
        }
        else
        {
            lines.Add(Loc.T("nodes.import.preview.groupsZero"));
        }

        if (preview.Rules.Count > 0)
        {
            lines.Add(Loc.F("nodes.import.preview.rules", preview.Rules.Count));
            lines.AddRange(preview.Rules.Select(rule => $"  · {rule}"));
        }
        else
        {
            lines.Add(Loc.T("nodes.import.preview.rulesZero"));
        }

        ImportPreviewText.Text = string.Join(Environment.NewLine, lines);
        ImportPreviewBox.IsVisible = true;
        ImportError.Text = string.Empty;
        ImportError.IsVisible = false;
        ImportConfirmButton.IsEnabled = !_busy && preview.Nodes.Count > 0;
    }

    /// <summary>Show a failure verbatim. A failed preview invalidates what was on screen.</summary>
    public void ShowImportError(string message)
    {
        ImportError.Text = message;
        ImportError.IsVisible = !string.IsNullOrEmpty(message);
        _importPreview = null;
        ImportConfirmButton.IsEnabled = false;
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
        ImportCard.MaxHeight = max;
        LinkCard.MaxHeight = max;
        QrCard.MaxHeight = max;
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
        BatchExportButton.IsEnabled = !_busy && count > 0;
        BatchDeleteButton.Content = count > 0 ? Loc.F("nodes.bulk.deleteN", count) : Loc.T("nodes.bulkDelete");
        BatchTagButton.Content = count > 0 ? Loc.F("nodes.bulk.tagN", count) : Loc.T("nodes.bulkTag");
        BatchExportButton.Content = count > 0 ? Loc.F("nodes.bulk.exportN", count) : Loc.T("nodes.bulkExport");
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
            ? Loc.T("nodes.empty.core")
            : Loc.F("nodes.count.total", total);

        if (_visible.Count != total && !string.IsNullOrEmpty(query))
        {
            summary += Loc.F("nodes.count.filtered", _visible.Count);
        }

        if (checkedCount > 0)
        {
            summary += Loc.F("nodes.count.selected", checkedCount);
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

    private void OnImportOpen(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        OpenImport();
    }

    private void OnImportTextChanged(object? sender, TextChangedEventArgs e)
    {
        // An edit after a preview means the preview no longer describes what
        // would be written; drop it instead of letting confirm ship stale text.
        if (_importPreview is null)
        {
            return;
        }

        _importPreview = null;
        ImportPreviewBox.IsVisible = false;
        ImportPreviewText.Text = string.Empty;
        ImportConfirmButton.IsEnabled = false;
    }

    private async void OnImportPaste(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            ShowImportError(Loc.T("common.error.noClipboard"));
            return;
        }

        try
        {
            // Avalonia 11.3 obsolete IClipboard.GetTextAsync in favour of this
            // extension (it returns null instead of throwing on an empty board).
            var text = await clipboard.TryGetTextAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                ShowImportError(Loc.T("nodes.error.clipboardEmpty"));
                return;
            }

            ImportText.Text = text;
            ImportText.Focus();
        }
        catch (Exception error)
        {
            ShowImportError(error.Message);
        }
    }

    private async void OnImportFile(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            ShowImportError(Loc.T("common.error.noPicker"));
            return;
        }

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc.T("nodes.import.pickerTitle"),
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType(Loc.T("home.fact.config"))
                    {
                        Patterns = ["*.yaml", "*.yml", "*.json", "*.txt", "*.conf"],
                    },
                ],
            });
            if (files.Count == 0)
            {
                return;
            }

            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                ShowImportError(Loc.T("nodes.import.fileEmpty"));
                return;
            }

            ImportText.Text = text;
            ImportText.Focus();
        }
        catch (Exception error)
        {
            // The exception's own sentence, not a rewritten one.
            ShowImportError(error.Message);
        }
    }

    private void OnImportPreview(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var text = ImportText.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowImportError(Loc.T("nodes.import.needText"));
            return;
        }

        ShowImportError(string.Empty);
        ImportPreviewRequested?.Invoke(this, new NodeImportPreviewRequest(text));
    }

    private void OnImportConfirm(object? sender, RoutedEventArgs e)
    {
        if (_busy || _importPreview is not { Nodes.Count: > 0 })
        {
            return;
        }

        var text = ImportText.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowImportError(Loc.T("nodes.import.needText"));
            return;
        }

        ImportRequested?.Invoke(this, new NodeImportRequest(text));
    }

    private void OnImportCancel(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        CloseImport();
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

        AskDelete(ids, Loc.F("nodes.confirm.bulkDelete", ids.Count));
    }

    private void OnTagSelected(object? sender, RoutedEventArgs e)
    {
        var ids = _source.Where(node => node.IsSelected).Select(node => node.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        OpenTagDialog(ids, Loc.F("nodes.confirm.selectedCount", ids.Count));
    }

    private void OnExportSelected(object? sender, RoutedEventArgs e)
    {
        var ids = _source.Where(node => node.IsSelected).Select(node => node.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        ExportLinksRequested?.Invoke(this, ids);
    }

    private void OnLinkOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            LinkRequested?.Invoke(this, node);
        }
    }

    private void OnQrOne(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            QrRequested?.Invoke(this, node);
        }
    }

    private void OnLinkClose(object? sender, RoutedEventArgs e)
    {
        CloseLinkDialog();
    }

    private void OnQrClose(object? sender, RoutedEventArgs e)
    {
        CloseQrDialog();
    }

    private async void OnLinkCopy(object? sender, RoutedEventArgs e)
    {
        var text = LinkText.Text ?? string.Empty;
        if (text.Length == 0)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            LinkError.Text = Loc.T("common.error.noClipboard");
            LinkError.IsVisible = true;
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            var count = text
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Length;
            LinkInfo.Text = Loc.F("nodes.link.copiedN", count);
            LinkInfo.IsVisible = true;
        }
        catch (Exception error)
        {
            LinkError.Text = error.Message;
            LinkError.IsVisible = true;
        }
    }

    private async void OnQrCopy(object? sender, RoutedEventArgs e)
    {
        if (_qrLink.Length == 0)
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            ShowNotice(Loc.T("common.error.noClipboard"), true);
            return;
        }

        try
        {
            await clipboard.SetTextAsync(_qrLink);
            ShowNotice(Loc.T("nodes.link.copied"), false);
        }
        catch (Exception error)
        {
            ShowNotice(error.Message, true);
        }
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

    private void OnOfflineDelay(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NodeItem node })
        {
            OfflineDelayRequested?.Invoke(this, node);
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
            AskDelete([node.Id], Loc.F("nodes.confirm.deleteOne", node.Name));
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
        TagTargets.Text = Loc.F("nodes.editor.target", targets);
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
            ShowTagError(Loc.T("nodes.tag.empty"));
            return;
        }

        if (tag.StartsWith("sub:", StringComparison.Ordinal))
        {
            ShowTagError(Loc.T("nodes.tag.reservedPrefix"));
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
        UuidLabel.Text = kind == "Vmess" ? Loc.T("nodes.editor.uuidHint") : "uuid";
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
            EditorKindHint.Text = Loc.T("nodes.editor.xrayUnsupported");
            EditorKindHint.Classes.Set("field-error", true);
        }
        else
        {
            EditorKindHint.Text = Loc.T("nodes.editor.note");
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
            ShowFieldError(NameError, Loc.T("nodes.validation.name"));
            valid = false;
        }

        if (server.Length == 0)
        {
            ShowFieldError(ServerError, Loc.T("nodes.validation.server"));
            valid = false;
        }

        if (!int.TryParse(portText, out var port) || port < 1 || port > 65535)
        {
            ShowFieldError(PortError, Loc.T("nodes.validation.port"));
            valid = false;
        }

        var protocolKind = KindOf(FormProtocol, "Vless");
        if (protocolKind is "Vless" or "Vmess" or "Tuic"
            && string.IsNullOrWhiteSpace(FormUuid.Text))
        {
            ShowFieldError(UuidError, Loc.T("nodes.validation.uuid"));
            valid = false;
        }

        if (protocolKind is "Trojan" or "Shadowsocks" or "Hysteria2" or "Tuic"
            && string.IsNullOrEmpty(FormPassword.Text))
        {
            ShowFieldError(PasswordError, Loc.T("nodes.validation.password"));
            valid = false;
        }

        if (protocolKind == "Shadowsocks" && string.IsNullOrWhiteSpace(FormMethod.Text))
        {
            ShowFieldError(MethodError, Loc.T("nodes.validation.method"));
            valid = false;
        }

        var pins = SplitLines(FormPins.Text);
        foreach (var pin in pins)
        {
            if (!IsHex64(pin))
            {
                ShowFieldError(PinsError, Loc.F("nodes.validation.pin", pin));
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
            ShowEditorError(Loc.T("nodes.validation.alterId"));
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