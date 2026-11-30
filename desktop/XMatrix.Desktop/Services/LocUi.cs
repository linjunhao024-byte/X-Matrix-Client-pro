using Avalonia.Controls;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// Small binding helper for the handful of labels that live in XAML. Each Bind
/// call sets the text once and then re-sets it whenever <see cref="Loc.Changed"/>
/// fires, so a language switch repaints the shell without restarting it.
///
/// Controls live as long as their window/page, and the shell creates each page
/// once, so the handlers on the static event are bounded — no per-frame cost,
/// no growing list.
/// </summary>
public static class LocUi
{
    /// <summary>Bind a TextBlock's text to one key.</summary>
    public static void Bind(TextBlock target, string key)
    {
        void Apply() => target.Text = Loc.T(key);
        Apply();
        Loc.Changed += Apply;
    }

    /// <summary>Bind a Button / CheckBox / ComboBoxItem label to one key.</summary>
    public static void BindContent(ContentControl target, string key)
    {
        void Apply() => target.Content = Loc.T(key);
        Apply();
        Loc.Changed += Apply;
    }

    /// <summary>Bind a tooltip to one key.</summary>
    public static void BindTip(Control target, string key)
    {
        void Apply() => ToolTip.SetTip(target, Loc.T(key));
        Apply();
        Loc.Changed += Apply;
    }
}
