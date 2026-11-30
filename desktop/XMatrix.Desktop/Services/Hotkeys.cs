using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace XMatrix.Desktop.Services;

/// <summary>
/// Which action a chord is bound to. The numeric values are the ids handed to
/// <c>RegisterHotKey</c> and returned in <c>WM_HOTKEY</c>'s <c>wParam</c>; they
/// deliberately match the Tauri build (<c>src-tauri/src/hotkeys.rs</c>) so one
/// settings document means the same thing to both front ends.
/// </summary>
public enum HotkeyAction
{
    Toggle = 1,
    Window = 2,
    Mode = 3,
    TestAll = 4,
}

/// <summary>The four actions in the order the settings page lists them.</summary>
public static class HotkeyActions
{
    public static readonly HotkeyAction[] All =
    [
        HotkeyAction.Toggle,
        HotkeyAction.Window,
        HotkeyAction.Mode,
        HotkeyAction.TestAll,
    ];

    public static bool TryFromId(int id, out HotkeyAction action)
    {
        switch (id)
        {
            case 1: action = HotkeyAction.Toggle; return true;
            case 2: action = HotkeyAction.Window; return true;
            case 3: action = HotkeyAction.Mode; return true;
            case 4: action = HotkeyAction.TestAll; return true;
            default: action = default; return false;
        }
    }

    /// <summary>The key in the core's settings document that holds this chord.</summary>
    public static string SettingsKey(this HotkeyAction action) => action switch
    {
        HotkeyAction.Toggle => "hotkey_toggle",
        HotkeyAction.Window => "hotkey_window",
        HotkeyAction.Mode => "hotkey_mode",
        HotkeyAction.TestAll => "hotkey_test_all",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    public static string DisplayName(this HotkeyAction action) => action switch
    {
        HotkeyAction.Toggle => Loc.T("hotkey.action.toggle"),
        HotkeyAction.Window => Loc.T("hotkey.action.window"),
        HotkeyAction.Mode => Loc.T("hotkey.action.mode"),
        HotkeyAction.TestAll => Loc.T("hotkey.action.testAll"),
        _ => action.ToString(),
    };
}

public enum HotkeyParseStatus
{
    /// <summary>Empty text: the user switched this chord off on purpose.</summary>
    Disabled,

    Ok,

    Invalid,
}

/// <summary>One parsed chord: modifier bits plus a virtual-key code.</summary>
public readonly record struct HotkeyCombination(uint Modifiers, uint VirtualKey)
{
    /// <summary>Canonical spelling (modifiers in a fixed order, key uppercased).</summary>
    public string Label => HotkeyParser.Label(Modifiers, VirtualKey);

    /// <summary>What actually goes to <c>RegisterHotKey</c>.</summary>
    public uint RegisterFlags => Modifiers | HotkeyParser.ModNoRepeat;
}

public sealed record HotkeyParseResult(HotkeyParseStatus Status, HotkeyCombination? Combination, string? Error);

/// <summary>
/// Parses the text held in the settings document into a <see cref="HotkeyCombination"/>.
/// The grammar, the accepted keys and the wording of every failure mirror
/// <c>src-tauri/src/hotkeys.rs</c> so a chord the core would accept is accepted
/// here, and a bad one is refused with the same sentence. Pure and stateless:
/// the unit tests exercise it without a window or a core.
/// </summary>
public static class HotkeyParser
{
    // Windows modifier bits as RegisterHotKey wants them (control is 0x2, shift 0x4).
    public const uint ModAlt = 0x1;
    public const uint ModControl = 0x2;
    public const uint ModShift = 0x4;
    public const uint ModWin = 0x8;

    /// <summary>Holding the chord must not fire it fifty times a second.</summary>
    public const uint ModNoRepeat = 0x4000;

    /// <summary>Parse a value the way the app uses it: blank text means "off".</summary>
    public static HotkeyParseResult ParseOptional(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new HotkeyParseResult(HotkeyParseStatus.Disabled, null, null);
        }
        return Parse(raw);
    }

    /// <summary>Parse exactly as the core does; empty text is an error here.</summary>
    public static HotkeyParseResult Parse(string? raw)
    {
        string text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return Invalid(Loc.T("hotkey.err.empty"));
        }

        uint modifiers = 0;
        uint key = 0;
        bool hasKey = false;
        string[] tokens = text.Split('+');
        for (int index = 0; index < tokens.Length; index++)
        {
            string token = tokens[index].Trim();
            if (token.Length == 0)
            {
                return Invalid(Loc.F("hotkey.err.emptyToken", text));
            }
            bool isLast = index + 1 == tokens.Length;
            string lowered = token.ToLowerInvariant();
            uint? modifier = lowered switch
            {
                "ctrl" or "control" => ModControl,
                "alt" => ModAlt,
                "shift" => ModShift,
                "win" or "meta" or "super" => ModWin,
                _ => null,
            };
            if (modifier is { } bit)
            {
                if (isLast)
                {
                    return Invalid(Loc.F("hotkey.err.modifierLast", token));
                }
                if ((modifiers & bit) != 0)
                {
                    return Invalid(Loc.F("hotkey.err.duplicateModifier", token));
                }
                modifiers |= bit;
                continue;
            }
            if (!isLast)
            {
                return Invalid(Loc.F("hotkey.err.keyNotLast", token));
            }
            if (!TryKeyCode(token, out key))
            {
                return Invalid(Loc.F("hotkey.err.unknownKey", token));
            }
            hasKey = true;
        }

        if (!hasKey)
        {
            return Invalid(Loc.F("hotkey.err.noKey", text));
        }
        return new HotkeyParseResult(HotkeyParseStatus.Ok, new HotkeyCombination(modifiers, key), null);
    }

    private static HotkeyParseResult Invalid(string message)
        => new(HotkeyParseStatus.Invalid, null, message);

    /// <summary>Virtual-key code for one key token.</summary>
    private static bool TryKeyCode(string token, out uint code)
    {
        code = 0;
        string upper = token.ToUpperInvariant();
        if (upper.Length == 1)
        {
            char c = upper[0];
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                code = c;
                return true;
            }
        }
        if (upper.Length >= 2 && upper[0] == 'F'
            && int.TryParse(upper.AsSpan(1), out int fn) && fn is >= 1 and <= 24)
        {
            code = (uint)(0x70 + fn - 1);
            return true;
        }
        code = upper switch
        {
            "SPACE" => 0x20,
            "ENTER" or "RETURN" => 0x0D,
            "TAB" => 0x09,
            "ESC" or "ESCAPE" => 0x1B,
            "BACKSPACE" => 0x08,
            "INSERT" => 0x2D,
            "DELETE" or "DEL" => 0x2E,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            _ => 0,
        };
        return code != 0;
    }

    /// <summary>Inverse of <see cref="TryKeyCode"/> for the keys we accept.</summary>
    public static string Label(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>(4);
        if ((modifiers & ModControl) != 0)
        {
            parts.Add("Ctrl");
        }
        if ((modifiers & ModAlt) != 0)
        {
            parts.Add("Alt");
        }
        if ((modifiers & ModShift) != 0)
        {
            parts.Add("Shift");
        }
        if ((modifiers & ModWin) != 0)
        {
            parts.Add("Win");
        }

        string key = KeyName(virtualKey);
        return parts.Count == 0 ? key : string.Join("+", parts) + "+" + key;
    }

    private static string KeyName(uint vk)
    {
        if ((vk is >= 0x41 and <= 0x5A) || (vk is >= 0x30 and <= 0x39))
        {
            return ((char)vk).ToString();
        }
        if (vk is >= 0x70 and <= 0x87)
        {
            return "F" + (vk - 0x70 + 1);
        }
        return vk switch
        {
            0x20 => "Space",
            0x0D => "Enter",
            0x09 => "Tab",
            0x1B => "Esc",
            0x08 => "Backspace",
            0x2D => "Insert",
            0x2E => "Delete",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "PageUp",
            0x22 => "PageDown",
            0x26 => "Up",
            0x28 => "Down",
            0x25 => "Left",
            0x27 => "Right",
            _ => $"VK{vk:X2}",
        };
    }
}

/// <summary>What happened to one action when the chords were (re)registered.</summary>
public sealed record HotkeyRegistration
{
    public required HotkeyAction Action { get; init; }
    public required string Raw { get; init; }
    public required HotkeyParseStatus Status { get; init; }
    public required string Message { get; init; }

    public bool Ok => Status == HotkeyParseStatus.Ok;
}

/// <summary>
/// Owns the <c>RegisterHotKey</c> registrations for the main window and the
/// <c>WM_HOTKEY</c> message hook. One instance per window: the hook is added to
/// the window's Avalonia <see cref="TopLevel"/> and removed on dispose.
///
/// This is deliberately not static. The Tauri build needed a dedicated message
/// thread because its hidden window was on a thread that did not pump; Avalonia
/// already runs a message loop for its top level, so registering against that
/// window is enough and the hook is called on the UI thread.
/// </summary>
internal sealed class HotkeyService : IDisposable
{
    private const uint WmHotkey = 0x0312;
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private readonly TopLevel _topLevel;
    private readonly IntPtr _hwnd;
    private readonly Action<HotkeyAction> _dispatch;
    private readonly Win32Properties.CustomWndProcHookCallback _hook;
    private readonly Dictionary<HotkeyAction, HotkeyCombination> _registered = [];
    private bool _hooked;

    public HotkeyService(TopLevel topLevel, IntPtr hwnd, Action<HotkeyAction> dispatch)
    {
        _topLevel = topLevel;
        _hwnd = hwnd;
        _dispatch = dispatch;
        _hook = OnWndProc;

        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        Win32Properties.AddWndProcHookCallback(_topLevel, _hook);
        _hooked = true;
    }

    public bool CanRegister => OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero && _hooked;

    private IntPtr OnWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey)
        {
            return IntPtr.Zero;
        }

        int id = unchecked((int)(wParam.ToInt64() & 0xFFFF));
        if (HotkeyActions.TryFromId(id, out HotkeyAction action))
        {
            handled = true;
            _dispatch(action);
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Unregister everything, then register the actions in <paramref name="rawByAction"/>.
    /// A blank value is "off"; a bad value or a refused chord is reported, never
    /// silently dropped. The other three still register when one fails.
    /// </summary>
    public IReadOnlyList<HotkeyRegistration> RegisterAll(IReadOnlyDictionary<HotkeyAction, string> rawByAction)
    {
        UnregisterAll();

        var results = new List<HotkeyRegistration>(HotkeyActions.All.Length);
        foreach (HotkeyAction action in HotkeyActions.All)
        {
            rawByAction.TryGetValue(action, out string? raw);
            raw = (raw ?? string.Empty).Trim();

            HotkeyParseResult parsed = HotkeyParser.ParseOptional(raw);
            switch (parsed.Status)
            {
                case HotkeyParseStatus.Disabled:
                    results.Add(new HotkeyRegistration
                    {
                        Action = action,
                        Raw = raw,
                        Status = HotkeyParseStatus.Disabled,
                        Message = Loc.T("settings.hotkey.unregistered"),
                    });
                    MainWindow.Log($"热键：{action.DisplayName()} 留空，不注册。");
                    continue;

                case HotkeyParseStatus.Invalid:
                    string error = parsed.Error ?? Loc.T("hotkey.err.badCombo");
                    results.Add(new HotkeyRegistration
                    {
                        Action = action,
                        Raw = raw,
                        Status = HotkeyParseStatus.Invalid,
                        Message = error,
                    });
                    MainWindow.Log($"热键：{action.DisplayName()}「{raw}」解析失败：{error}");
                    continue;
            }

            HotkeyCombination combo = parsed.Combination!.Value;
            if (!CanRegister)
            {
                string reason = Loc.T("hotkey.err.noWindow");
                results.Add(new HotkeyRegistration
                {
                    Action = action,
                    Raw = raw,
                    Status = HotkeyParseStatus.Invalid,
                    Message = reason,
                });
                MainWindow.Log($"热键：{action.DisplayName()}「{combo.Label}」{reason}。");
                continue;
            }

            if (RegisterHotKey(_hwnd, (int)action, combo.RegisterFlags, combo.VirtualKey))
            {
                _registered[action] = combo;
                results.Add(new HotkeyRegistration
                {
                    Action = action,
                    Raw = raw,
                    Status = HotkeyParseStatus.Ok,
                    Message = Loc.F("hotkey.state.registered", combo.Label),
                });
                MainWindow.Log($"热键：已注册 {action.DisplayName()} → {combo.Label}（id={(int)action}）");
            }
            else
            {
                int code = Marshal.GetLastWin32Error();
                string message = code == ErrorHotkeyAlreadyRegistered
                    ? Loc.T("hotkey.state.occupied")
                    : Loc.F("hotkey.state.failed", code);
                results.Add(new HotkeyRegistration
                {
                    Action = action,
                    Raw = raw,
                    Status = HotkeyParseStatus.Invalid,
                    Message = message,
                });
                MainWindow.Log($"热键：注册 {action.DisplayName()}「{combo.Label}」失败：{message}（Win32 {code}）");
            }
        }
        return results;
    }

    public void UnregisterAll()
    {
        if (!OperatingSystem.IsWindows())
        {
            _registered.Clear();
            return;
        }
        foreach (HotkeyAction action in _registered.Keys.ToArray())
        {
            UnregisterHotKey(_hwnd, (int)action);
        }
        _registered.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_hooked)
        {
            try
            {
                Win32Properties.RemoveWndProcHookCallback(_topLevel, _hook);
            }
            catch (Exception error)
            {
                MainWindow.Log($"热键：移除消息钩子失败：{error.GetType().Name}: {error.Message}");
            }
            _hooked = false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
