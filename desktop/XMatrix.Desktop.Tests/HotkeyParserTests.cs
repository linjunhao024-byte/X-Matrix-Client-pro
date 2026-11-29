using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S8: the chord grammar and the id mapping. These mirror src-tauri/src/hotkeys.rs
/// sentence for sentence, so the shell and the Tauri build accept and refuse the
/// same text. Everything here is pure — no window, no core, no product process.
/// </summary>
public sealed class HotkeyParserTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Blank_optional_value_is_off(string? raw)
    {
        HotkeyParseResult result = HotkeyParser.ParseOptional(raw);
        Assert.Equal(HotkeyParseStatus.Disabled, result.Status);
        Assert.Null(result.Combination);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Blank_strict_value_is_an_error()
    {
        HotkeyParseResult result = HotkeyParser.Parse("");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("快捷键不能是空的；留空即表示关掉这一项", result.Error);
    }

    [Fact]
    public void Control_shift_m_parses_to_the_m_key()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl+Shift+M");
        Assert.Equal(HotkeyParseStatus.Ok, result.Status);
        HotkeyCombination combo = result.Combination!.Value;
        Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModShift, combo.Modifiers);
        Assert.Equal((uint)'M', combo.VirtualKey);
        Assert.Equal("Ctrl+Shift+M", combo.Label);
    }

    [Fact]
    public void Parsing_is_case_insensitive()
    {
        HotkeyParseResult lower = HotkeyParser.Parse("ctrl+shift+m");
        Assert.Equal(HotkeyParseStatus.Ok, lower.Status);
        Assert.Equal("Ctrl+Shift+M", lower.Combination!.Value.Label);
    }

    [Fact]
    public void Win_meta_and_super_are_all_the_windows_modifier()
    {
        foreach (string token in new[] { "Win", "Meta", "Super" })
        {
            HotkeyParseResult result = HotkeyParser.Parse($"{token}+A");
            Assert.Equal(HotkeyParseStatus.Ok, result.Status);
            Assert.Equal(HotkeyParser.ModWin, result.Combination!.Value.Modifiers);
            Assert.Equal("Win+A", result.Combination!.Value.Label);
        }
    }

    [Fact]
    public void F12_maps_to_its_virtual_key_and_back()
    {
        HotkeyParseResult result = HotkeyParser.Parse("F12");
        Assert.Equal(HotkeyParseStatus.Ok, result.Status);
        Assert.Equal(0x7Bu, result.Combination!.Value.VirtualKey);
        Assert.Equal("F12", result.Combination!.Value.Label);
    }

    [Fact]
    public void Alt_space_works_and_keeps_modifier_order()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Alt+Space");
        Assert.Equal(HotkeyParseStatus.Ok, result.Status);
        Assert.Equal(HotkeyParser.ModAlt, result.Combination!.Value.Modifiers);
        Assert.Equal(0x20u, result.Combination!.Value.VirtualKey);
        Assert.Equal("Alt+Space", result.Combination!.Value.Label);
    }

    [Fact]
    public void Label_orders_modifiers_ctrl_alt_shift_win()
    {
        // Any input order collapses to the fixed spelling order.
        HotkeyParseResult result = HotkeyParser.Parse("Win+Shift+Alt+Ctrl+K");
        Assert.Equal(HotkeyParseStatus.Ok, result.Status);
        Assert.Equal("Ctrl+Alt+Shift+Win+K", result.Combination!.Value.Label);
    }

    [Fact]
    public void Register_flags_add_norepeat()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl+Shift+X");
        Assert.Equal(
            HotkeyParser.ModControl | HotkeyParser.ModShift | HotkeyParser.ModNoRepeat,
            result.Combination!.Value.RegisterFlags);
    }

    [Fact]
    public void Unknown_key_names_the_token()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Nope");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal(
            "看不懂「Nope」这个按键；可以是 A–Z、0–9、F1–F24，或 Space/Enter/Tab/Esc/方向键",
            result.Error);
    }

    [Fact]
    public void Trailing_modifier_explains_what_is_missing()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl+Shift");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("「Shift」是修饰键，后面还要跟一个真正的按键，例如 Ctrl+Shift+X", result.Error);
    }

    [Fact]
    public void Repeated_modifier_is_rejected()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl+Ctrl+X");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("「Ctrl」出现了两次", result.Error);
    }

    [Fact]
    public void Key_before_last_is_rejected()
    {
        HotkeyParseResult result = HotkeyParser.Parse("X+Ctrl");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("「X」不是修饰键；一个快捷键只能有一个真正的按键，而且它要放在最后", result.Error);
    }

    [Fact]
    public void Empty_token_is_rejected()
    {
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl++X");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("快捷键「Ctrl++X」里有一个空的按键名", result.Error);
    }

    [Fact]
    public void Modifiers_only_has_no_key()
    {
        // All modifiers: every non-last token is a modifier, the last one trips the
        // trailing-modifier rule, so we never reach "no key". Cover the empty case
        // with whitespace-separated plus only.
        HotkeyParseResult result = HotkeyParser.Parse("Ctrl");
        Assert.Equal(HotkeyParseStatus.Invalid, result.Status);
        Assert.Equal("「Ctrl」是修饰键，后面还要跟一个真正的按键，例如 Ctrl+Shift+X", result.Error);
    }

    [Fact]
    public void Surrounding_whitespace_is_trimmed_per_token()
    {
        HotkeyParseResult result = HotkeyParser.Parse("  Ctrl + Shift + X  ");
        Assert.Equal(HotkeyParseStatus.Ok, result.Status);
        Assert.Equal("Ctrl+Shift+X", result.Combination!.Value.Label);
    }

    [Theory]
    [InlineData(1, HotkeyAction.Toggle)]
    [InlineData(2, HotkeyAction.Window)]
    [InlineData(3, HotkeyAction.Mode)]
    [InlineData(4, HotkeyAction.TestAll)]
    public void Ids_match_the_tauri_build(int id, HotkeyAction expected)
    {
        Assert.True(HotkeyActions.TryFromId(id, out HotkeyAction action));
        Assert.Equal(expected, action);
        Assert.Equal(id, (int)action);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(-1)]
    [InlineData(0x10001)]
    public void Unknown_ids_do_not_map(int id)
    {
        Assert.False(HotkeyActions.TryFromId(id, out _));
    }

    [Fact]
    public void Actions_map_to_the_settings_keys_in_order()
    {
        Assert.Equal("hotkey_toggle", HotkeyAction.Toggle.SettingsKey());
        Assert.Equal("hotkey_window", HotkeyAction.Window.SettingsKey());
        Assert.Equal("hotkey_mode", HotkeyAction.Mode.SettingsKey());
        Assert.Equal("hotkey_test_all", HotkeyAction.TestAll.SettingsKey());

        Assert.Equal(
            new[] { HotkeyAction.Toggle, HotkeyAction.Window, HotkeyAction.Mode, HotkeyAction.TestAll },
            HotkeyActions.All);
    }

    [Fact]
    public void Default_chords_parse()
    {
        Assert.Equal("Ctrl+Shift+X", HotkeyParser.Parse("Ctrl+Shift+X").Combination!.Value.Label);
        Assert.Equal("Ctrl+Shift+W", HotkeyParser.Parse("Ctrl+Shift+W").Combination!.Value.Label);
        Assert.Equal("Ctrl+Shift+M", HotkeyParser.Parse("Ctrl+Shift+M").Combination!.Value.Label);
        Assert.Equal("Ctrl+Shift+T", HotkeyParser.Parse("Ctrl+Shift+T").Combination!.Value.Label);
    }
}
