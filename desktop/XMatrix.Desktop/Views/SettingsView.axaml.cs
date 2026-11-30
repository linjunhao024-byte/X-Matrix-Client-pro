using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using XMatrix.Desktop.Models;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The settings page. It edits one whole document: the window reads
/// `settings/get_settings`, the view fills the form and, on 保存, rebuilds a
/// complete document (every field the core sent, including the ones this page
/// does not edit) and raises <see cref="SaveRequested"/>. Nothing here talks to
/// the core, so the window keeps owning the channel and the busy state.
///
/// Validation happens before the round trip on purpose: a port of 0 (mixed) or
/// 70000 is a form mistake, and saying why here beats a 400 whose sentence has
/// to be explained anyway. Whatever the core still rejects is printed verbatim
/// through <see cref="ShowNotice"/>.
/// </summary>
public partial class SettingsView : UserControl
{
    private JsonObject? _base;
    private bool _loading;

    /// <summary>
    /// The mode this form will write. It is a field instead of a passthrough
    /// from <see cref="_base"/> on purpose: 恢复默认 fills the defaults without
    /// replacing the base document, so a save after it would otherwise write
    /// whatever mode the last loaded document had — the mode box would say one
    /// thing and store.json another.
    /// </summary>
    private string _mode = "rule";

    /// <summary>What the running kernel was started with; null while it is off.</summary>
    private string? _runningMode;
    private bool _kernelRunning;

    private SystemProxyInfo? _proxy;
    private bool _canRestore;
    private IReadOnlyList<string> _staleItems = [];

    /// <summary>
    /// The last answer from the shell's own <c>RegisterHotKey</c> round, kept so a
    /// later <see cref="FillFrom"/> (a refresh re-reads the document) does not
    /// wipe the「已注册」/failure lines the hotkey card just painted. Null until
    /// the window has tried to register.
    /// </summary>
    private IReadOnlyList<HotkeyRegistration>? _hotkeyResults;

    public SettingsView()
    {
        InitializeComponent();

        // Static labels: bound once; Loc.Changed repaints them in place. The
        // long free-text paragraphs that have no catalog entry stay as written
        // and are listed in the P3D report as "仍写死".
        LocUi.Bind(AppearanceTitle, "settings.appearance");
        LocUi.Bind(AppearanceHint, "settings.accentHint");
        LocUi.Bind(PortsTitle, "settings.ports");
        LocUi.Bind(SystemProxyTitle, "about.caps.proxy");
        LocUi.BindContent(SystemProxyCheck, "settings.systemProxy");
        LocUi.Bind(KernelTitle, "settings.kernel.title");
        LocUi.BindContent(ReloadButton, "common.refresh");
        LocUi.BindContent(DefaultsButton, "settings.accentReset");
        LocUi.BindContent(SaveButton, "common.save");
        LocUi.Bind(ModeTitle, "settings.mode");
        LocUi.Bind(ModeHint, "settings.modeHint");
        LocUi.BindContent(ModeRuleButton, "settings.mode.rule");
        LocUi.BindContent(ModeGlobalButton, "settings.mode.global");
        LocUi.BindContent(ModeDirectButton, "settings.mode.direct");
        // Reuse the catalog key the Vue page already has for this exact action, so
        // the button follows the UI language instead of being a hard-coded sentence.
        LocUi.BindContent(StaleApplyButton, "settings.staleListApply");
        LocUi.BindContent(RestoreProxyButton, "settings.restoreProxy");

        // P4-S9: the kernel-update and kernel-service cards. Static labels are
        // bound here; the sentences built from a core answer are composed in
        // code and painted in place (Loc.Changed repaints the bound ones).
        LocUi.Bind(KernelUpdateTitle, "settings.kernel.updateTitle");
        LocUi.Bind(KernelUpdateHint, "settings.kernel.updateHint");
        LocUi.BindContent(KernelXrayCheck, "settings.kernel.check");
        LocUi.BindContent(KernelSingboxCheck, "settings.kernel.check");
        LocUi.BindContent(KernelXrayInstall, "settings.kernel.installUpstream");
        LocUi.BindContent(KernelSingboxInstall, "settings.kernel.installUpstream");
        LocUi.Bind(ServiceTitle, "settings.service.titleAdmin");
        LocUi.Bind(ServiceHint, "settings.service.hint");
        LocUi.BindContent(ServiceInstallButton, "settings.service.installAndStart");
        LocUi.BindContent(ServiceUninstallButton, "settings.service.uninstall");

        // The language box is the shell's own control: picking a value applies
        // immediately (to shell-ui.json) instead of waiting for 保存.
        LanguageCombo.SelectionChanged += OnLanguageSelectionChanged;
        Loc.Changed += ApplyLanguage;
        SelectTag(LanguageCombo, Loc.Current);
    }

    private void OnLanguageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // FillFrom assigns the box while _loading; that must not write the file.
        if (_loading)
        {
            return;
        }
        if (LanguageCombo.SelectedItem is ComboBoxItem { Tag: string language })
        {
            Loc.SetLanguage(language);
        }
    }

    /// <summary>Re-sync the few strings that are built at runtime, not bound.</summary>
    private void ApplyLanguage()
    {
        // Keep the combo on the live language even if something else changed it.
        SelectTag(LanguageCombo, Loc.Current);
        // Sentences assembled from catalog pieces (mode line, proxy state, stale
        // list) are rebuilt here so a language switch does not leave them behind.
        RenderModeRun();
        RenderProxy();
        RenderStale();
    }

    /// <summary>The complete document to write, built from the form.</summary>
    public event EventHandler<JsonObject>? SaveRequested;

    /// <summary>Re-read the document from the core.</summary>
    public event EventHandler? ReloadRequested;

    /// <summary>Restart the kernel so the stored document takes effect.</summary>
    public event EventHandler? StaleApplyRequested;

    /// <summary>Give the Windows proxy back (the core owns the registry write).</summary>
    public event EventHandler? RestoreProxyRequested;

    /// <summary>Fill the form from a document (the core's answer or a re-read).</summary>
    public void LoadDocument(JsonObject document)
    {
        _base = document;
        FillFrom(document);
        SaveButton.IsEnabled = true;
    }

    // ---- engine discovery (P4-S5) -----------------------------------------
    //
    // The paths above are what will be *saved*. This block is what the core
    // actually sees right now: /engine/engine_binaries resolves xray_binary /
    // singbox_binary to a real file and stats it, and /engine/engine_version
    // asks that file its own version. Both answers are the core's; nothing here
    // invents a "可执行" verdict, because EngineBinary has no such field.

    private readonly List<EngineInfoRow> _engineRows = [];

    private readonly Dictionary<string, EngineInfoRow> _engineRowsByKind =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>「重新读版本」: re-read binaries and versions (the window owns core).</summary>
    public event EventHandler? EngineRefreshRequested;

    /// <summary>「预览」: the window picks the kind and node and asks the core.</summary>
    public event EventHandler? EnginePreviewRequested;

    /// <summary>
    /// Fill the block from <c>/engine/engine_kinds</c> and
    /// <c>/engine/engine_binaries</c>. Rows are rebuilt only when the shape or a
    /// path changed, so a version that already arrived survives an ordinary
    /// refresh (the window refreshes often; re-spawning both kernels just to
    /// repaint the same two paths would be wasteful).
    /// </summary>
    public void SetEngineInfo(IReadOnlyList<string> kinds, IReadOnlyList<EngineBinaryInfo> binaries)
    {
        bool sameShape = _engineRows.Count == kinds.Count;
        for (int index = 0; sameShape && index < kinds.Count; index++)
        {
            EngineBinaryInfo? binary = FindBinary(binaries, kinds[index]);
            sameShape = string.Equals(_engineRows[index].Kind, kinds[index], StringComparison.OrdinalIgnoreCase)
                        && binary is not null
                        && _engineRows[index].Path == binary.Path
                        && _engineRows[index].Present == binary.Present;
        }
        if (sameShape)
        {
            return;
        }

        _engineRows.Clear();
        _engineRowsByKind.Clear();
        foreach (string kind in kinds)
        {
            EngineBinaryInfo? binary = FindBinary(binaries, kind);
            // A kind with no row from the core still gets a line, so "core 没给
            // 这一种" is visible instead of a missing section.
            EngineInfoRow row = binary is null
                ? new EngineInfoRow(kind, kind, Loc.T("settings.kernel.noPath"), false)
                : new EngineInfoRow(kind, binary.Name, binary.Path, binary.Present);
            _engineRows.Add(row);
            _engineRowsByKind[kind] = row;
        }

        EngineRows.ItemsSource = _engineRows;
        EngineRefreshButton.IsEnabled = kinds.Count > 0;
        EngineHint.Text = kinds.Count == 0
            ? Loc.T("settings.kernel.noKinds")
            : Loc.T("settings.kernel.binaryNote");
        if (_previewKind is { } kind2 && !_engineRowsByKind.ContainsKey(kind2))
        {
            SetPreviewAvailability(_previewNodeId, null);
        }
    }

    /// <summary>
    /// The version answer for one kind: either the kernel's own report or the
    /// core's refusal sentence, both verbatim. The row notifies, so the label
    /// changes without rebuilding the list.
    /// </summary>
    public void SetEngineVersion(string kind, string text)
    {
        if (_engineRowsByKind.TryGetValue(kind, out EngineInfoRow? row))
        {
            row.Version = text;
        }
    }

    private static EngineBinaryInfo? FindBinary(IReadOnlyList<EngineBinaryInfo> binaries, string kind)
    {
        foreach (EngineBinaryInfo binary in binaries)
        {
            if (string.Equals(binary.Kind, kind, StringComparison.OrdinalIgnoreCase))
            {
                return binary;
            }
        }
        return null;
    }

    private string? _previewNodeId;
    private string? _previewKind;

    /// <summary>
    /// Whether 「预览」 can do anything. It needs a node id and a known engine
    /// kind; when either is missing the button is disabled **and** the line next
    /// to it says which one is missing, so a grey button is never a mystery.
    /// </summary>
    public void SetPreviewAvailability(string? nodeId, string? kind)
    {
        _previewNodeId = nodeId;
        _previewKind = kind;
        bool ready = !string.IsNullOrEmpty(nodeId)
                     && !string.IsNullOrEmpty(kind)
                     && _engineRowsByKind.ContainsKey(kind!);
        EnginePreviewButton.IsEnabled = ready;
        EnginePreviewHint.Text = ready
            ? Loc.F("settings.preview.target", kind)
            : string.IsNullOrEmpty(nodeId)
                ? Loc.T("settings.preview.needNode")
                : string.IsNullOrEmpty(kind)
                    ? Loc.T("settings.preview.unknownKind")
                    : Loc.T("settings.preview.kindMissing");
    }

    /// <summary>Open the read-only preview with the document the core rendered.</summary>
    public void ShowPreview(string kind, string nodeLabel, string text)
    {
        PreviewHint.Text = Loc.F("settings.preview.summary", kind, nodeLabel);
        PreviewText.Text = text;
        PreviewLayer.IsVisible = true;
        PreviewCloseButton.Focus();
    }

    /// <summary>The core refused the preview: its sentence, verbatim, and no fake body.</summary>
    public void ShowPreviewFailure(string message)
    {
        PreviewHint.Text = message;
        PreviewText.Text = string.Empty;
        PreviewLayer.IsVisible = true;
        PreviewCloseButton.Focus();
    }

    public void ClosePreview() => PreviewLayer.IsVisible = false;

    private void OnPreviewClose(object? sender, RoutedEventArgs e) => ClosePreview();

    private void OnEngineRefresh(object? sender, RoutedEventArgs e) =>
        EngineRefreshRequested?.Invoke(this, EventArgs.Empty);

    private void OnEnginePreview(object? sender, RoutedEventArgs e) =>
        EnginePreviewRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Fill the form without replacing the base document. 恢复默认 uses this:
    /// the default values must not become the base of the next save, or saving
    /// would also reset the fields this page does not show (mode, last_node_id).
    /// </summary>
    public void FillDefaults()
    {
        FillFrom(SettingsDocument.Defaults());
        ShowNotice(Loc.T("settings.loadedDefaults"), false);
    }

    public void ShowNotice(string text, bool error)
    {
        NoticeText.Text = text;
        NoticeBar.Classes.Set("error", error);
        NoticeBar.Classes.Set("info", !error);
        NoticeBar.IsVisible = true;
    }

    public void ShowSaved(string text)
    {
        SaveStatus.Text = text;
        SaveButton.Content = Loc.T("common.save");
        SaveButton.IsEnabled = true;
        // A save that succeeded means the earlier "can't save" complaint no longer
        // applies; leaving the red bar up next to Loc.T("common.saved") reads as a contradiction.
        if (NoticeBar.Classes.Contains("error"))
        {
            NoticeBar.IsVisible = false;
        }
    }

    public void SetBusy(bool busy)
    {
        // No base document means there is nothing honest to save: a form that was
        // never loaded would otherwise write defaults over the stored settings.
        SaveButton.IsEnabled = !busy && _base is not null;
        ReloadButton.IsEnabled = !busy;
        DefaultsButton.IsEnabled = !busy;
        StaleApplyButton.IsEnabled = !busy;
        // The restore button has its own precondition (a core that can write the
        // registry); busy only takes it away while the call is in flight.
        RestoreProxyButton.IsEnabled = !busy && _canRestore;
        if (busy)
        {
            SaveButton.Content = Loc.T("common.saving");
        }
    }

    /// <summary>This shell's own registry-backed autostart state; null when unreadable.</summary>
    public void SetAutostartHint(bool? enabled)
    {
        // Reads this build's own value only: the Tauri build's `X-Matrix` entry
        // is a different program's setting and must not drive this switch.
        AutoStartCheck.IsChecked = enabled == true;
        AutostartHint.Text = enabled switch
        {
            true => Loc.F("settings.autostart.registered", AutostartService.RunKeyPath, AutostartService.ValueName),
            false => Loc.F("settings.autostart.notRegistered", AutostartService.RunKeyPath, AutostartService.ValueName),
            null => Loc.T("settings.autostart.unknown"),
        };
    }

    /// <summary>
    /// The switch as the user left it: what saving should register for the
    /// shell's own <c>X-Matrix Desktop</c> value. It never reaches the core's
    /// <c>auto_start</c> field — the save payload keeps whatever the core sent.
    /// </summary>
    public bool AutoStartWanted => AutoStartCheck.IsChecked == true;

    public void RenderDisconnected()
    {
        _base = null;
        SaveButton.IsEnabled = false;
        SaveStatus.Text = Loc.T("settings.error.coreDown");
        // The engine block is answered by the core too, so it forgets its rows
        // instead of leaving a stale path and version on screen.
        _engineRows.Clear();
        _engineRowsByKind.Clear();
        EngineRows.ItemsSource = null;
        EngineRefreshButton.IsEnabled = false;
        EnginePreviewButton.IsEnabled = false;
        EngineHint.Text = Loc.T("settings.kernel.coreDown");
        EnginePreviewHint.Text = Loc.T("settings.preview.coreDown");
        ClosePreview();

        // P4-S9: both new cards are answered by the core too, so they forget
        // their last answers instead of showing a stale tag or service state.
        RenderKernelDisconnected();
        RenderServiceDisconnected();
    }

    // ---- proxy mode (saved value, and what the running kernel has) ---------

    /// <summary>
    /// Select the saved mode. Called from the document and from a click; the
    /// payload builder reads the same field, so the box and the write cannot
    /// disagree even after 恢复默认 (which fills the form without touching
    /// <c>_base</c>).
    /// </summary>
    private void SetModeButtons(string mode)
    {
        _mode = mode is "global" or "direct" ? mode : "rule";
        foreach ((Button button, string tag) in ModeButtons())
        {
            button.Classes.Set("active", tag == _mode);
        }
        RenderModeRun();
    }

    private IEnumerable<(Button Button, string Tag)> ModeButtons()
    {
        yield return (ModeRuleButton, "rule");
        yield return (ModeGlobalButton, "global");
        yield return (ModeDirectButton, "direct");
    }

    private void OnModeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            SetModeButtons(tag);
        }
    }

    /// <summary>
    /// Say out loud whether the selected mode is the one the kernel is running.
    /// The mode is written into the kernel config at start, so "saved" and "in
    /// effect" are different answers and both are worth a line.
    /// </summary>
    public void SetModeRun(string? runningMode, bool kernelRunning)
    {
        _runningMode = runningMode;
        _kernelRunning = kernelRunning;
        RenderModeRun();
    }

    private void RenderModeRun()
    {
        ModeRunText.Text = _kernelRunning
            ? Loc.F("settings.mode.runningNote", CoreStatus.ModeLabel(_runningMode))
            : Loc.T("settings.mode.stoppedNote");
    }

    // ---- saved but not running (stale config) ------------------------------

    /// <summary>
    /// Show the fields whose saved value the running kernel does not have yet.
    /// The window owns the comparison (it has both the document and /status);
    /// this method only words it from the catalog, because the sentence and the
    /// button label already exist in the Vue app and must read the same here.
    /// </summary>
    public void ShowStale(IReadOnlyList<string> items)
    {
        _staleItems = items;
        RenderStale();
    }

    private void RenderStale()
    {
        if (_staleItems.Count == 0)
        {
            StaleBar.IsVisible = false;
            StaleText.Text = string.Empty;
            return;
        }
        string joined = string.Join(Loc.T("settings.stale.sep"), _staleItems);
        StaleText.Text = Loc.T("settings.staleList").Replace("{items}", joined);
        StaleBar.Classes.Set("error", false);
        StaleBar.Classes.Set("info", true);
        StaleBar.IsVisible = true;
    }

    private void OnStaleApply(object? sender, RoutedEventArgs e)
        => StaleApplyRequested?.Invoke(this, EventArgs.Empty);

    // ---- real system-proxy state ------------------------------------------

    /// <summary>
    /// Render what the registry really holds, not what the checkbox above says.
    /// <paramref name="canRestore"/> is "a core is reachable to do the write";
    /// when it is false the button still shows but explains why it cannot act,
    /// instead of disappearing and leaving the user to guess.
    /// </summary>
    public void SetProxyStatus(SystemProxyInfo? status, bool canRestore)
    {
        _proxy = status;
        _canRestore = canRestore;
        if (status is not null)
        {
            ProxyErrorText.Text = string.Empty;
            ProxyErrorText.IsVisible = false;
        }
        RenderProxy();
    }

    public void ShowProxyFailure(string message)
    {
        ProxyErrorText.Text = message;
        ProxyErrorText.IsVisible = true;
    }

    private void RenderProxy()
    {
        if (_proxy is { } proxy)
        {
            string pac = string.IsNullOrEmpty(proxy.PacUrl) ? Loc.T("settings.pacNone") : proxy.PacUrl!;
            PacStateText.Text = $"{Loc.T("settings.pacState")} {pac}";

            string state = $"{Loc.T("settings.proxyState")} "
                + (proxy.Enabled ? Loc.T("settings.proxyOn") : Loc.T("settings.proxyOff"));
            if (!string.IsNullOrEmpty(proxy.Server))
            {
                state += " " + Loc.T("settings.proxyServer").Replace("{server}", proxy.Server);
            }
            if (proxy.Active)
            {
                // "held" means the snapshot we wrote is still in place, which is
                // the only case the restore button can undo.
                state += Loc.T("settings.proxyHeldSuffix");
            }
            ProxyStateText.Text = state;
        }
        else
        {
            PacStateText.Text = $"{Loc.T("settings.pacState")} —";
            ProxyStateText.Text = _canRestore
                ? Loc.F("settings.sysproxy.readFailed", Loc.T("settings.proxyState"))
                : Loc.F("settings.sysproxy.coreDown", Loc.T("settings.proxyState"));
        }

        RestoreProxyButton.IsEnabled = _canRestore;
        ToolTip.SetTip(
            RestoreProxyButton,
            _canRestore
                ? Loc.T("settings.sysproxy.restoreNote")
                : Loc.T("settings.sysproxy.coreDownRestore"));
    }

    private void OnRestoreProxy(object? sender, RoutedEventArgs e)
        => RestoreProxyRequested?.Invoke(this, EventArgs.Empty);

    // ---- elevation (TUN needs an elevated core) ---------------------------

    /// <summary>Raised by the Loc.T("settings.elevate.restart") button; the window owns the relaunch.</summary>
    public event EventHandler? ElevationRestartRequested;

    /// <summary>
    /// Render the elevation answer from <c>POST /elevate/app_elevated</c>. Three
    /// states, kept distinct: true = already administrator, false = not an
    /// administrator (the button is offered), null = the core did not answer (the
    /// button is disabled and the line says so) — "unknown" must never read as
    /// "not admin", because TUN and system proxy fail differently.
    /// </summary>
    public void SetElevation(bool? elevated)
    {
        if (ElevationText is null)
        {
            return;
        }

        switch (elevated)
        {
            case true:
                // Wording is fixed by the acceptance sheet; the cause lives on the
                // disabled button (label + tooltip) so it is visible, not guessed.
                ElevationText.Text = Loc.T("settings.elevate.admin");
                ElevationButton.Content = Loc.T("settings.elevate.notNeeded");
                ElevationButton.IsEnabled = false;
                ToolTip.SetTip(ElevationButton, Loc.T("settings.elevate.alreadyAdmin"));
                break;
            case false:
                ElevationText.Text = Loc.T("settings.elevate.user");
                ElevationButton.Content = Loc.T("settings.elevate.restart");
                ElevationButton.IsEnabled = true;
                ToolTip.SetTip(ElevationButton, Loc.T("settings.elevate.uacNote"));
                break;
            default:
                ElevationText.Text = Loc.T("settings.elevate.unknown");
                ElevationButton.Content = Loc.T("settings.elevate.restart");
                ElevationButton.IsEnabled = false;
                ToolTip.SetTip(ElevationButton, Loc.T("settings.elevate.coreDown"));
                break;
        }

        ElevationError.Text = string.Empty;
        ElevationError.IsVisible = false;
    }

    /// <summary>
    /// Show why the elevated relaunch did not happen (UAC declined, exe path
    /// missing…). The shell keeps running: declining elevation is not an exit.
    /// </summary>
    public void ShowElevationFailure(string message)
    {
        ElevationError.Text = message;
        ElevationError.IsVisible = true;
    }

    private void OnElevationRestart(object? sender, RoutedEventArgs e)
        => ElevationRestartRequested?.Invoke(this, EventArgs.Empty);

    // ---- hotkey feedback (the core's 400 sentence, pinned under its box) ---

    /// <summary>
    /// Pin the core's verbatim rejection sentence under the hotkey box it is
    /// about. The core message names either the whole raw string ("快捷键「…」…")
    /// or the offending token ("看不懂「Nope」…"), never the field, so attribution
    /// is a literal match against what each box currently holds. Returns true when
    /// a box was found; false means the sentence stays only in the notice bar —
    /// it is never attached to a box by guesswork.
    /// </summary>
    public bool ShowHotkeyIssue(string message)
    {
        bool matched = false;
        foreach ((TextBox box, TextBlock hint) in HotkeyRows())
        {
            string raw = (box.Text ?? string.Empty).Trim();
            if (raw.Length == 0 || !HotkeyMessageMentions(message, raw))
            {
                continue;
            }

            hint.Text = message;
            hint.Classes.Set("muted", false);
            hint.Classes.Set("field-error", true);
            hint.IsVisible = true;
            matched = true;
        }
        return matched;
    }

    private static bool HotkeyMessageMentions(string message, string raw)
    {
        // Whole string first ("快捷键「Ctrl+Shift+Nope」里…"), then each token
        // ("「Nope」…"). Case-insensitive: the user may type ctrl+shift+nope while
        // the core echoes the canonical spelling in the duplicate-key message.
        if (message.Contains("「" + raw + "」", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string token in raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Length > 0 && message.Contains("「" + token + "」", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private (TextBox Box, TextBlock Hint)[] HotkeyRows() =>
    [
        (HotkeyToggleBox, HotkeyToggleHint),
        (HotkeyWindowBox, HotkeyWindowHint),
        (HotkeyModeBox, HotkeyModeHint),
        (HotkeyTestAllBox, HotkeyTestAllHint),
    ];

    private void OnHotkeyTextChanged(object? sender, TextChangedEventArgs e)
    {
        // Editing a row clears its old complaint; the next save re-judges it.
        foreach ((TextBox box, TextBlock hint) in HotkeyRows())
        {
            if (ReferenceEquals(box, sender))
            {
                SetHotkeyHint(hint, box.Text);
                return;
            }
        }
    }

    /// <summary>An empty box means "not registered"; a filled one stays quiet.</summary>
    private static void SetHotkeyHint(TextBlock hint, string? text)
    {
        bool empty = string.IsNullOrWhiteSpace(text);
        hint.Text = empty ? Loc.T("settings.hotkey.unregistered") : string.Empty;
        hint.Classes.Set("field-error", false);
        hint.Classes.Set("muted", true);
        hint.IsVisible = empty;
    }

    // ---- P4-S8: what the shell's own RegisterHotKey actually answered ------

    /// <summary>
    /// Paint one line per hotkey row from the shell's registration round: 「已注册」
    /// or the verbatim reason it failed, and raise the page-top banner when any
    /// chord the user asked for did not take. A blank row is intentionally off and
    /// is not a failure.
    /// </summary>
    public void ShowHotkeyRegistration(IReadOnlyList<HotkeyRegistration> results)
    {
        _hotkeyResults = results;
        ApplyHotkeyResults();
    }

    /// <summary>
    /// No message hook, or no window handle: every row says why, and the banner
    /// is up. Never silent — a switch that looks on while nothing is registered is
    /// the exact bug this slice exists to remove.
    /// </summary>
    public void ShowHotkeyUnavailable(string reason)
    {
        // Model an "all four refused" round so a later FillFrom (any refresh)
        // repaints the same thing instead of quietly clearing the complaint.
        var boxes = HotkeyBoxes();
        _hotkeyResults = HotkeyActions.All
            .Select(action => new HotkeyRegistration
            {
                Action = action,
                Raw = (boxes[action].Text ?? string.Empty).Trim(),
                Status = HotkeyParseStatus.Invalid,
                Message = reason,
            })
            .ToList();
        ApplyHotkeyResults();
        HotkeyBannerText.Text = Loc.T("settings.hotkey.unavailable") + reason;
        HotkeyBanner.IsVisible = true;
    }

    private Dictionary<HotkeyAction, TextBox> HotkeyBoxes() => new()
    {
        [HotkeyAction.Toggle] = HotkeyToggleBox,
        [HotkeyAction.Window] = HotkeyWindowBox,
        [HotkeyAction.Mode] = HotkeyModeBox,
        [HotkeyAction.TestAll] = HotkeyTestAllBox,
    };

    private void ApplyHotkeyResults()
    {
        if (_hotkeyResults is null)
        {
            return;
        }

        var rows = new Dictionary<HotkeyAction, TextBlock>
        {
            [HotkeyAction.Toggle] = HotkeyToggleHint,
            [HotkeyAction.Window] = HotkeyWindowHint,
            [HotkeyAction.Mode] = HotkeyModeHint,
            [HotkeyAction.TestAll] = HotkeyTestAllHint,
        };

        int failed = 0;
        string? first = null;
        foreach (HotkeyRegistration result in _hotkeyResults)
        {
            if (!rows.TryGetValue(result.Action, out TextBlock? hint))
            {
                continue;
            }

            switch (result.Status)
            {
                case HotkeyParseStatus.Disabled:
                    SetHotkeyHint(hint, string.Empty);
                    break;
                case HotkeyParseStatus.Ok:
                    hint.Text = result.Message;
                    hint.Classes.Set("muted", true);
                    hint.Classes.Set("field-error", false);
                    hint.IsVisible = true;
                    break;
                default:
                    hint.Text = result.Message;
                    hint.Classes.Set("muted", false);
                    hint.Classes.Set("field-error", true);
                    hint.IsVisible = true;
                    failed++;
                    first ??= Loc.F("hotkey.failedItem", result.Action.DisplayName(), result.Message);
                    break;
            }
        }

        if (failed > 0)
        {
            HotkeyBannerText.Text = Loc.F("settings.hotkey.failedCount", failed, first);
            HotkeyBanner.IsVisible = true;
        }
        else
        {
            HotkeyBannerText.Text = string.Empty;
            HotkeyBanner.IsVisible = false;
        }
    }

    private void FillFrom(JsonObject document)
    {
        _loading = true;
        try
        {
            // The mode has its own card; it is read from the document here so the
            // box always shows the stored value, and written back explicitly in
            // TryBuildPayload from this same field.
            _mode = SettingsDocument.Str(document, "mode", "rule");
            SetModeButtons(_mode);

            MixedPortBox.Text = SettingsDocument.Int(document, "mixed_port", 7890).ToString(CultureInfo.InvariantCulture);
            ApiPortBox.Text = SettingsDocument.Int(document, "api_port", 9090).ToString(CultureInfo.InvariantCulture);
            HttpPortBox.Text = SettingsDocument.Int(document, "http_port", 0).ToString(CultureInfo.InvariantCulture);
            SocksPortBox.Text = SettingsDocument.Int(document, "socks_port", 0).ToString(CultureInfo.InvariantCulture);
            AllowLanCheck.IsChecked = SettingsDocument.Flag(document, "allow_lan", false);

            SystemProxyCheck.IsChecked = SettingsDocument.Flag(document, "system_proxy", false);
            PacEnabledCheck.IsChecked = SettingsDocument.Flag(document, "pac_enabled", false);
            ProxyBypassBox.Text = SettingsDocument.Str(document, "proxy_bypass", SettingsDocument.DefaultBypass);

            TunEnabledCheck.IsChecked = SettingsDocument.Flag(document, "tun_enabled", false);
            SelectTag(TunStackCombo, SettingsDocument.Str(document, "tun_stack", "mixed"));

            XrayBinaryBox.Text = SettingsDocument.Str(document, "xray_binary", string.Empty);
            SingboxBinaryBox.Text = SettingsDocument.Str(document, "singbox_binary", string.Empty);
            SelectTag(LogLevelCombo, SettingsDocument.Str(document, "log_level", "warn"));
            // `auto_start` is the Tauri build's launch-at-login field and is not
            // shown here: the 「开机自启」 switch owns the shell's own
            // `X-Matrix Desktop` value, filled from the registry by
            // SetAutostartHint. Reading the core's flag into the switch would
            // make the switch lie about (and later overwrite) the core's entry.
            AutoConnectCheck.IsChecked = SettingsDocument.Flag(document, "auto_connect", false);
            StartMinimizedCheck.IsChecked = SettingsDocument.Flag(document, "start_minimized", false);
            CloseToTrayCheck.IsChecked = SettingsDocument.Flag(document, "close_to_tray", true);

            TestUrlBox.Text = SettingsDocument.Str(document, "test_url", "http://www.gstatic.com/generate_204");
            TestTimeoutBox.Text = SettingsDocument.Int(document, "test_timeout_ms", 3000).ToString(CultureInfo.InvariantCulture);
            TestConcurrencyBox.Text = SettingsDocument.Int(document, "test_concurrency", 2).ToString(CultureInfo.InvariantCulture);
            AutoTestMinutesBox.Text = SettingsDocument.Int(document, "auto_test_minutes", 0).ToString(CultureInfo.InvariantCulture);
            TestOnStartCheck.IsChecked = SettingsDocument.Flag(document, "test_on_start", false);

            DnsServersBox.Text = SettingsDocument.Str(document, "dns_servers", string.Empty);
            MuxEnabledCheck.IsChecked = SettingsDocument.Flag(document, "mux_enabled", false);
            MuxConcurrencyBox.Text = SettingsDocument.Int(document, "mux_concurrency", 8).ToString(CultureInfo.InvariantCulture);
            FragmentEnabledCheck.IsChecked = SettingsDocument.Flag(document, "fragment_enabled", false);
            FragmentLengthBox.Text = SettingsDocument.Str(document, "fragment_length", "100-200");
            FragmentIntervalBox.Text = SettingsDocument.Str(document, "fragment_interval", "10-20");
            SubscriptionUserAgentBox.Text = SettingsDocument.Str(document, "subscription_user_agent", string.Empty);
            SubscriptionViaProxyCheck.IsChecked = SettingsDocument.Flag(document, "subscription_via_proxy", false);

            WebdavUrlBox.Text = SettingsDocument.Str(document, "webdav_url", string.Empty);
            WebdavUsernameBox.Text = SettingsDocument.Str(document, "webdav_username", string.Empty);
            WebdavViaProxyCheck.IsChecked = SettingsDocument.Flag(document, "webdav_via_proxy", false);

            HotkeyToggleBox.Text = SettingsDocument.Str(document, "hotkey_toggle", SettingsDocument.DefaultHotkeyToggle);
            HotkeyWindowBox.Text = SettingsDocument.Str(document, "hotkey_window", SettingsDocument.DefaultHotkeyWindow);
            HotkeyModeBox.Text = SettingsDocument.Str(document, "hotkey_mode", SettingsDocument.DefaultHotkeyMode);
            HotkeyTestAllBox.Text = SettingsDocument.Str(document, "hotkey_test_all", SettingsDocument.DefaultHotkeyTestAll);

            // TextChanged already ran per box, but a same-value assignment raises no
            // event, so refresh all four explicitly: a rejected row must not keep
            // its old red sentence after a successful save re-reads the document.
            // P4-S8: prefer the last registration answer (「已注册」/failure) over
            // the empty default, so a refresh does not erase what the OS said.
            if (_hotkeyResults is not null)
            {
                ApplyHotkeyResults();
            }
            else
            {
                foreach ((TextBox box, TextBlock hint) in HotkeyRows())
                {
                    SetHotkeyHint(hint, box.Text);
                }
            }

            PromptElevationCheck.IsChecked = SettingsDocument.Flag(document, "prompt_elevation", true);
            LiteModeCheck.IsChecked = SettingsDocument.Flag(document, "lite_mode", false);
            // The combo is driven by the shell's live language (shell-ui.json),
            // not by the core document's own `language` field: otherwise opening
            // Settings would quietly flip the UI back to the core's default.
            SelectTag(LanguageCombo, Loc.Current);
        }
        finally
        {
            _loading = false;
        }
        SaveStatus.Text = string.Empty;
        ApplyMutualExclusion();
        UpdateEffectivePort();
    }

    private static void SelectTag(ComboBox combo, string tag)
    {
        for (var index = 0; index < combo.ItemCount; index++)
        {
            if (combo.Items[index] is ComboBoxItem { Tag: string value } && value == tag)
            {
                combo.SelectedIndex = index;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private static string SelectedTag(ComboBox combo)
        => combo.SelectedItem is ComboBoxItem { Tag: string value } ? value : string.Empty;

    /// <summary>
    /// §58: TUN and the system proxy cannot both be on, so opening TUN disables
    /// the proxy switch and turns it off (storing both-on would only fail later,
    /// at start). PAC is only meaningful under the system proxy, so it follows
    /// the proxy switch's enabled state but keeps its stored value.
    /// </summary>
    private void ApplyMutualExclusion()
    {
        bool tun = TunEnabledCheck.IsChecked == true;
        SystemProxyCheck.IsEnabled = !tun;
        if (tun && SystemProxyCheck.IsChecked == true)
        {
            SystemProxyCheck.IsChecked = false;
        }
        SystemProxyHint.Text = tun
            ? Loc.T("settings.tun.proxyOffNote")
            : Loc.T("settings.sysproxy.note");

        bool proxyOn = !tun && SystemProxyCheck.IsChecked == true;
        PacEnabledCheck.IsEnabled = proxyOn;
        PacHint.Opacity = proxyOn ? 1.0 : 0.55;
    }

    private void OnTunToggled(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }
        ApplyMutualExclusion();
    }

    private void OnSystemProxyToggled(object? sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }
        ApplyMutualExclusion();
    }

    private void OnPortTextChanged(object? sender, TextChangedEventArgs e) => UpdateEffectivePort();

    private void UpdateEffectivePort()
    {
        if (EffectivePortText is null)
        {
            return;
        }
        bool mixedOk = TryParsePort(MixedPortBox.Text, out int mixed);
        bool apiOk = TryParsePort(ApiPortBox.Text, out int api);
        bool httpOk = TryParsePort(HttpPortBox.Text, out int http);
        bool socksOk = TryParsePort(SocksPortBox.Text, out int socks);
        if (!mixedOk || !apiOk || !httpOk || !socksOk || mixed <= 0)
        {
            EffectivePortText.Text = Loc.T("settings.ports.invalid");
            EffectivePortText.Opacity = 0.55;
            return;
        }
        EffectivePortText.Opacity = 1.0;
        int effectiveHttp = http == 0 ? mixed : http;
        int effectiveSocks = socks == 0 ? mixed : socks;
        string httpNote = http == 0 ? Loc.T("settings.ports.followMixed") : string.Empty;
        string socksNote = socks == 0 ? Loc.T("settings.ports.followMixed") : string.Empty;
        EffectivePortText.Text =
            Loc.F("settings.ports.summary", mixed, effectiveHttp, httpNote, effectiveSocks, socksNote, api);
    }

    private void OnReload(object? sender, RoutedEventArgs e)
        => ReloadRequested?.Invoke(this, EventArgs.Empty);

    private void OnDefaults(object? sender, RoutedEventArgs e) => FillDefaults();

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (!TryBuildPayload(out var payload, out var error))
        {
            ShowNotice(error!, true);
            NoticeBar.IsVisible = true;
            return;
        }
        SaveRequested?.Invoke(this, payload);
    }

    /// <summary>
    /// Build the whole document from the form. Every rule mirrors
    /// `Settings::validate()` in src-tauri/src/domain/settings.rs so the message
    /// a user sees first is the specific one, not a bare 400.
    /// </summary>
    private bool TryBuildPayload(out JsonObject payload, out string? error)
    {
        payload = _base?.DeepClone() as JsonObject ?? SettingsDocument.Defaults();
        error = null;

        if (!TryReadPort(MixedPortBox, Loc.T("settings.mixedPortLabel"), min: 1024, max: 65535, out int mixed, out error))
        {
            return false;
        }
        if (!TryReadPort(ApiPortBox, Loc.T("settings.apiPort"), min: 1024, max: 65535, out int api, out error))
        {
            return false;
        }
        if (!TryReadPort(HttpPortBox, Loc.T("settings.httpPort"), min: 0, max: 65535, out int http, out error))
        {
            return false;
        }
        if (!TryReadPort(SocksPortBox, Loc.T("settings.socksPort"), min: 0, max: 65535, out int socks, out error))
        {
            return false;
        }
        if (mixed == api)
        {
            error = Loc.T("settings.validation.mixedApiSame");
            return false;
        }
        if (http != 0 && http == api)
        {
            error = Loc.T("settings.validation.httpApiSame");
            return false;
        }
        if (socks != 0 && socks == api)
        {
            error = Loc.T("settings.validation.socksApiSame");
            return false;
        }

        string testUrl = (TestUrlBox.Text ?? string.Empty).Trim();
        if (testUrl.Length == 0)
        {
            error = Loc.T("settings.validation.testUrlEmpty");
            return false;
        }
        if (!testUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            error = Loc.T("settings.validation.testUrlScheme");
            return false;
        }
        if (!TryReadRange(TestTimeoutBox, Loc.T("settings.testTimeout"), 500, 20000, out int timeout, out error)
            || !TryReadRange(TestConcurrencyBox, Loc.T("settings.testConcurrency"), 1, 16, out int concurrency, out error)
            || !TryReadRange(MuxConcurrencyBox, Loc.T("settings.muxConcurrency"), 1, 128, out int mux, out error)
            || !TryReadRange(AutoTestMinutesBox, Loc.T("settings.testOnStartMinutes"), 0, 1440, out int autoMinutes, out error))
        {
            return false;
        }

        if (!TryCheckDns(DnsServersBox.Text, out error))
        {
            return false;
        }

        bool fragment = FragmentEnabledCheck.IsChecked == true;
        string fragmentLength = (FragmentLengthBox.Text ?? string.Empty).Trim();
        string fragmentInterval = (FragmentIntervalBox.Text ?? string.Empty).Trim();
        if (fragment)
        {
            if (!TryCheckRangePair(fragmentLength, Loc.T("settings.fragmentLength"), out error))
            {
                return false;
            }
            if (!TryCheckRangePair(fragmentInterval, Loc.T("settings.fragmentInterval"), out error))
            {
                return false;
            }
        }

        bool tun = TunEnabledCheck.IsChecked == true;
        bool proxy = SystemProxyCheck.IsChecked == true;
        if (tun && proxy)
        {
            error = Loc.T("settings.validation.tunProxyBoth");
            return false;
        }

        // Written from the mode card, never inherited from _base. FillDefaults fills
        // the form without replacing _base, so a passthrough would write the mode
        // of the last loaded document while the card showed another value.
        payload["mode"] = _mode;
        payload["mixed_port"] = mixed;
        payload["api_port"] = api;
        payload["http_port"] = http;
        payload["socks_port"] = socks;
        payload["allow_lan"] = AllowLanCheck.IsChecked == true;

        payload["system_proxy"] = proxy;
        payload["pac_enabled"] = proxy && PacEnabledCheck.IsChecked == true;
        payload["proxy_bypass"] = ProxyBypassBox.Text ?? string.Empty;

        payload["tun_enabled"] = tun;
        payload["tun_stack"] = SelectedTag(TunStackCombo);

        payload["xray_binary"] = (XrayBinaryBox.Text ?? string.Empty).Trim();
        payload["singbox_binary"] = (SingboxBinaryBox.Text ?? string.Empty).Trim();
        payload["log_level"] = SelectedTag(LogLevelCombo);
        // auto_start is deliberately NOT written here: it belongs to the Tauri
        // build's own launch-at-login (`X-Matrix`). The 「开机自启」 switch owns the
        // shell's `X-Matrix Desktop` value instead, so this payload keeps the
        // core's value from `_base` and a shell save never rewrites that entry.
        payload["auto_connect"] = AutoConnectCheck.IsChecked == true;
        payload["start_minimized"] = StartMinimizedCheck.IsChecked == true;
        payload["close_to_tray"] = CloseToTrayCheck.IsChecked == true;

        payload["test_url"] = testUrl;
        payload["test_timeout_ms"] = timeout;
        payload["test_concurrency"] = concurrency;
        payload["auto_test_minutes"] = autoMinutes;
        payload["test_on_start"] = TestOnStartCheck.IsChecked == true;

        payload["dns_servers"] = (DnsServersBox.Text ?? string.Empty).Trim();
        payload["mux_enabled"] = MuxEnabledCheck.IsChecked == true;
        payload["mux_concurrency"] = mux;
        payload["fragment_enabled"] = fragment;
        payload["fragment_length"] = fragmentLength;
        payload["fragment_interval"] = fragmentInterval;
        payload["subscription_user_agent"] = (SubscriptionUserAgentBox.Text ?? string.Empty).Trim();
        payload["subscription_via_proxy"] = SubscriptionViaProxyCheck.IsChecked == true;

        payload["webdav_url"] = (WebdavUrlBox.Text ?? string.Empty).Trim();
        payload["webdav_username"] = (WebdavUsernameBox.Text ?? string.Empty).Trim();
        payload["webdav_via_proxy"] = WebdavViaProxyCheck.IsChecked == true;

        payload["hotkey_toggle"] = (HotkeyToggleBox.Text ?? string.Empty).Trim();
        payload["hotkey_window"] = (HotkeyWindowBox.Text ?? string.Empty).Trim();
        payload["hotkey_mode"] = (HotkeyModeBox.Text ?? string.Empty).Trim();
        payload["hotkey_test_all"] = (HotkeyTestAllBox.Text ?? string.Empty).Trim();

        payload["prompt_elevation"] = PromptElevationCheck.IsChecked == true;
        payload["lite_mode"] = LiteModeCheck.IsChecked == true;
        payload["language"] = Loc.Current;
        return true;
    }

    private static bool TryParsePort(string? text, out int value)
        => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    private static bool TryReadPort(TextBox box, string label, int min, int max, out int value, out string? error)
    {
        error = null;
        if (!TryParsePort(box.Text, out value))
        {
            error = Loc.F("settings.validation.intRequired", label);
            return false;
        }
        if (value < min)
        {
            error = min <= 0
                ? Loc.F("settings.validation.notNegative", label)
                : Loc.F("settings.validation.tooLow", label, min, value);
            return false;
        }
        if (value > max)
        {
            error = Loc.F("settings.validation.tooHigh", label, max, value);
            return false;
        }
        return true;
    }

    private static bool TryReadRange(TextBox box, string label, int min, int max, out int value, out string? error)
    {
        error = null;
        if (!int.TryParse((box.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            error = Loc.F("settings.validation.intRequired", label);
            return false;
        }
        if (value < min || value > max)
        {
            error = Loc.F("settings.validation.outOfRange", label, min, max, value);
            return false;
        }
        return true;
    }

    private static bool TryCheckDns(string? text, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }
        foreach (string raw in text.Split(['\n', '\r', ',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            string entry = raw.Trim();
            if (entry.Length == 0)
            {
                continue;
            }
            if (entry.StartsWith("tls://", StringComparison.OrdinalIgnoreCase)
                || entry.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(entry, UriKind.Absolute, out _))
                {
                    error = Loc.F("settings.validation.dnsInvalid", entry);
                    return false;
                }
                continue;
            }
            if (!IPAddress.TryParse(entry, out _))
            {
                error = Loc.F("settings.validation.dnsLiteral", entry);
                return false;
            }
        }
        return true;
    }

    private static bool TryCheckRangePair(string text, string label, out string? error)
    {
        error = null;
        string[] parts = text.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int low)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int high)
            || low <= 0
            || high <= 0
            || low >= high)
        {
            error = Loc.F("settings.validation.rangeShape", label);
            return false;
        }
        return true;
    }

    // ── 外观 / accent ────────────────────────────────────────────────────────
    // The accent is not part of the core document: it lives in shell-ui.json and
    // the window applies it. This view only collects the choice, which is why it
    // stays out of TryBuildPayload and the save round trip.

    /// <summary>
    /// The accent the user picked: a preset id, a normalised <c>#rrggbb</c>, or
    /// null for the default. Invalid input never reaches this event.
    /// </summary>
    public event EventHandler<string?>? AccentChanged;

    /// <summary>Show which accent is in force (called on load and after each apply).</summary>
    public void LoadAccent(string? accent)
    {
        string id = AccentTheme.Resolve(accent).Id;
        string custom = id.StartsWith('#') ? id : string.Empty;
        AccentCustomBox.Text = custom;
        AccentCurrent.Text = Loc.T("settings.accent.current") + AccentTheme.Describe(accent);
        AccentError.IsVisible = false;
        foreach (Control child in AccentChips.Children)
        {
            child.Classes.Set(
                "active",
                child is Button { Tag: string tag } && string.Equals(tag, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void OnAccentPreset(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not Button { Tag: string id })
        {
            return;
        }
        ChooseAccent(id);
    }

    private void OnAccentApply(object? sender, RoutedEventArgs e)
    {
        if (!AccentTheme.TryParseHex(AccentCustomBox.Text, out string hex))
        {
            AccentError.Text = Loc.T("settings.validation.color");
            AccentError.IsVisible = true;
            return;
        }
        ChooseAccent(hex);
    }

    private void OnAccentReset(object? sender, RoutedEventArgs e) => ChooseAccent(null);

    private void ChooseAccent(string? accent)
    {
        string? normalized = AccentTheme.Normalize(accent);
        LoadAccent(normalized);
        AccentChanged?.Invoke(this, normalized);
    }

    // ---- P4-S9: kernel update ---------------------------------------------
    //
    // Two rows (xray / sing-box), each with 「检查更新」and 「更新到上游版本」.
    // Everything the core says — the upstream tag, the byte count, the refusal
    // for a custom path, the sha256 verdict — is shown as it came. The window
    // owns the core round trip and the busy gate; this view only paints.

    /// <summary>「检查更新」was clicked for one kernel; the window asks the core.</summary>
    public event EventHandler<string>? KernelCheckRequested;

    /// <summary>「更新到上游版本」was clicked for one kernel.</summary>
    public event EventHandler<string>? KernelInstallRequested;

    private readonly Dictionary<string, KernelRelease> _kernelReleases =
        new(StringComparer.OrdinalIgnoreCase);

    private (TextBlock Current, TextBlock Upstream, Button Check, Button Install, TextBlock Progress)
        KernelRow(string kind) => string.Equals(kind, "sing-box", StringComparison.OrdinalIgnoreCase)
            ? (KernelSingboxCurrent, KernelSingboxUpstream, KernelSingboxCheck, KernelSingboxInstall, KernelSingboxProgress)
            : (KernelXrayCurrent, KernelXrayUpstream, KernelXrayCheck, KernelXrayInstall, KernelXrayProgress);

    private void OnKernelCheck(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind })
        {
            KernelCheckRequested?.Invoke(this, kind);
        }
    }

    private void OnKernelInstall(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string kind })
        {
            KernelInstallRequested?.Invoke(this, kind);
        }
    }

    /// <summary>Disable one kernel row while the core looks upstream.</summary>
    public void BeginKernelCheck(string kind)
    {
        var (_, _, check, install, progress) = KernelRow(kind);
        check.IsEnabled = false;
        install.IsEnabled = false;
        progress.Text = Loc.T("settings.kernel.checking");
        progress.IsVisible = true;
    }

    /// <summary>Disable one kernel row while the core downloads and swaps.</summary>
    public void BeginKernelInstall(string kind)
    {
        var (_, _, check, install, progress) = KernelRow(kind);
        check.IsEnabled = false;
        install.IsEnabled = false;
        progress.Text = Loc.T("settings.kernel.installingReplace");
        progress.IsVisible = true;
    }

    /// <summary>Re-enable a row after a check/install (success or failure).</summary>
    public void EndKernelBusy(string kind)
    {
        var (_, _, check, install, progress) = KernelRow(kind);
        check.IsEnabled = true;
        // 「更新到上游版本」 only makes sense once we know there is an upstream
        // to update to; before the first successful check there is not.
        install.IsEnabled = _kernelReleases.ContainsKey(kind);
        progress.IsVisible = false;
        progress.Text = string.Empty;
    }

    /// <summary>
    /// Paint a check answer: local version (or 未安装), the upstream tag with the
    /// archive's byte count, and — on its own line — the core's note verbatim
    /// (e.g. 「订阅设置为走代理，但内核没有运行，这一次是直连拉的」).
    /// </summary>
    public void SetKernelRelease(KernelRelease release)
    {
        _kernelReleases[release.Kind] = release;
        var (current, upstream, _, _, _) = KernelRow(release.Kind);

        current.Text = Loc.T("settings.kernel.currentRow").Replace(
            "{current}",
            string.IsNullOrWhiteSpace(release.Current) ? Loc.T("settings.kernel.notInstalled") : release.Current!);
        upstream.Text = Loc.T("settings.kernel.upstreamRow")
            .Replace("{tag}", release.Tag)
            .Replace("{bytes}", KernelFormat.ByteCount(release.Bytes));

        string summary = Loc.T("settings.kernel.checkResult")
            .Replace("{tag}", release.Tag)
            .Replace("{bytes}", KernelFormat.ByteCount(release.Bytes));
        if (!string.IsNullOrWhiteSpace(release.Current))
        {
            int? comparison = KernelFormat.CompareVersions(release.Version, release.Current);
            if (comparison is > 0)
            {
                summary += "，" + Loc.T("settings.kernel.updateAvailable");
            }
            else if (comparison == 0)
            {
                summary += "，" + Loc.T("settings.kernel.isLatest");
            }
        }
        if (!string.IsNullOrWhiteSpace(release.Note))
        {
            // Verbatim, on its own line: the note explains the route the core
            // actually used and must not be reworded here.
            summary += "\n" + release.Note;
        }

        KernelUpdateNotice.Text = summary;
        KernelUpdateNotice.Classes.Set("muted", true);
        KernelUpdateNotice.Classes.Set("field-error", false);
        KernelUpdateNotice.IsVisible = true;
    }

    /// <summary>
    /// Paint an install outcome. The sentence says whether the sha256 was
    /// verified and whether there was an old file kept as <c>.old</c>; a
    /// <c>verified=false</c> result says 「上游没给摘要，未核对」 and never
    /// 「已核对」.
    /// </summary>
    public void SetKernelUpdate(KernelUpdate update)
    {
        var (current, _, _, _, progress) = KernelRow(update.Kind);
        current.Text = Loc.T("settings.kernel.currentRow").Replace("{current}", update.Version);
        progress.IsVisible = false;
        progress.Text = string.Empty;

        var parts = new List<string>
        {
            Loc.T("settings.kernel.updated").Replace("{version}", update.Version),
            Loc.T(update.Verified ? "settings.kernel.checksumOk" : "settings.kernel.checksumLocal")
                .Replace("{hash}", KernelFormat.ShortHash(update.Sha256)),
            Loc.T(update.Replaced ? "settings.kernel.oldKept" : "settings.kernel.noOld"),
            Loc.T(update.Restarted ? "settings.kernel.restarted" : "settings.kernel.notRestarted"),
        };
        if (!string.IsNullOrWhiteSpace(update.Note))
        {
            parts.Add(update.Note!);
        }

        KernelUpdateNotice.Text = string.Join(" · ", parts);
        KernelUpdateNotice.Classes.Set("muted", true);
        KernelUpdateNotice.Classes.Set("field-error", false);
        KernelUpdateNotice.IsVisible = true;
    }

    /// <summary>
    /// A check/install was refused: print the core's sentence verbatim, in the
    /// card, and leave the row usable.
    /// </summary>
    public void ShowKernelFailure(string kind, string message)
    {
        var (_, _, _, _, progress) = KernelRow(kind);
        progress.IsVisible = false;
        progress.Text = string.Empty;
        KernelUpdateNotice.Text = message;
        KernelUpdateNotice.Classes.Set("muted", false);
        KernelUpdateNotice.Classes.Set("field-error", true);
        KernelUpdateNotice.IsVisible = true;
    }

    /// <summary>
    /// Seed the 「本机」line from the version the engine block already read, so the
    /// row is not blank before the first check. Never overwrites a real check
    /// answer for that kind.
    /// </summary>
    public void SetKernelLocal(string kind, string? text)
    {
        if (_kernelReleases.ContainsKey(kind))
        {
            return;
        }
        var (current, _, _, _, _) = KernelRow(kind);
        current.Text = Loc.T("settings.kernel.currentRow").Replace(
            "{current}",
            string.IsNullOrWhiteSpace(text) ? Loc.T("settings.kernel.notInstalled") : text!);
    }

    /// <summary>Core not reachable: forget the answers and say why the rows are blank.</summary>
    public void RenderKernelDisconnected()
    {
        _kernelReleases.Clear();
        foreach (string kind in new[] { "xray", "sing-box" })
        {
            var (current, upstream, check, install, progress) = KernelRow(kind);
            current.Text = Loc.T("settings.kernel.currentRow").Replace("{current}", "—");
            upstream.Text = Loc.T("settings.kernel.upstreamRow").Replace("{tag}", "—").Replace("{bytes}", "—");
            check.IsEnabled = false;
            install.IsEnabled = false;
            progress.IsVisible = false;
            progress.Text = string.Empty;
        }
        KernelUpdateNotice.Text = Loc.T("settings.kernel.coreDownCheck");
        KernelUpdateNotice.Classes.Set("muted", true);
        KernelUpdateNotice.Classes.Set("field-error", false);
        KernelUpdateNotice.IsVisible = true;
    }

    // ---- P4-S9: kernel service --------------------------------------------

    /// <summary>「安装并启动服务」was clicked; the window asks the core.</summary>
    public event EventHandler? ServiceInstallRequested;

    /// <summary>「卸载服务」was clicked.</summary>
    public event EventHandler? ServiceUninstallRequested;

    private void OnServiceInstall(object? sender, RoutedEventArgs e)
        => ServiceInstallRequested?.Invoke(this, EventArgs.Empty);

    private void OnServiceUninstall(object? sender, RoutedEventArgs e)
        => ServiceUninstallRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Paint the service state from the core's answer — never inferred from the
    /// click. <see cref="ServiceState.Detail"/> is the core's sentence verbatim.
    /// </summary>
    public void SetServiceState(ServiceState state)
    {
        ServiceInstalledText.Text = Loc.T(state.Installed
            ? "settings.service.stateOn"
            : "settings.service.stateOff");
        ServiceRunningText.Text = Loc.T(state.Running
            ? "settings.service.runningOn"
            : "settings.service.runningOff");
        ServiceDetail.Text = state.Detail;

        if (!string.IsNullOrWhiteSpace(state.EnginesDir))
        {
            ServiceEngines.Text = Loc.T("settings.service.enginesDir").Replace("{dir}", state.EnginesDir!);
            ServiceEngines.IsVisible = true;
        }
        else
        {
            ServiceEngines.Text = string.Empty;
            ServiceEngines.IsVisible = false;
        }

        ServiceInstallButton.IsEnabled = true;
        ServiceUninstallButton.IsEnabled = true;
        ServiceNotice.IsVisible = false;
        ServiceNotice.Text = string.Empty;
    }

    /// <summary>Disable the two buttons while the SCM round trip is in flight.</summary>
    public void SetServiceBusy(bool busy, string? pending = null)
    {
        ServiceInstallButton.IsEnabled = !busy;
        ServiceUninstallButton.IsEnabled = !busy;
        if (pending is not null)
        {
            ServiceNotice.Text = pending;
            ServiceNotice.Classes.Set("muted", true);
            ServiceNotice.Classes.Set("field-error", false);
            ServiceNotice.IsVisible = true;
        }
    }

    /// <summary>
    /// The core refused install/uninstall (e.g. not an administrator): its
    /// sentence verbatim, and both buttons usable again. No fake success.
    /// </summary>
    public void ShowServiceFailure(string message)
    {
        ServiceInstallButton.IsEnabled = true;
        ServiceUninstallButton.IsEnabled = true;
        ServiceNotice.Text = message;
        ServiceNotice.Classes.Set("muted", false);
        ServiceNotice.Classes.Set("field-error", true);
        ServiceNotice.IsVisible = true;
    }

    /// <summary>Core not reachable: neither button can do anything honest.</summary>
    public void RenderServiceDisconnected()
    {
        ServiceInstalledText.Text = Loc.T("settings.service.stateOff");
        ServiceRunningText.Text = Loc.T("settings.service.runningOff");
        ServiceDetail.Text = Loc.T("settings.service.disconnected");
        ServiceEngines.Text = string.Empty;
        ServiceEngines.IsVisible = false;
        ServiceInstallButton.IsEnabled = false;
        ServiceUninstallButton.IsEnabled = false;
        ServiceNotice.IsVisible = false;
        ServiceNotice.Text = string.Empty;
    }
}
