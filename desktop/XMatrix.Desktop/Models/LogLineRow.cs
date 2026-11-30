namespace XMatrix.Desktop.Models;

/// <summary>
/// One displayed log line. The row carries its own UIA id because the page
/// virtualizes the list: a constant id on the template would collapse every
/// line into one element in the automation tree (the same I-12 trap the node
/// and group rows already hit). The ordinal is the row's 1-based position in
/// what is on screen, so <c>logs-line-3</c> always means "the third visible
/// line", even after filtering.
/// </summary>
public sealed class LogLineRow
{
    public LogLineRow(int ordinal, string text)
    {
        Ordinal = ordinal;
        Text = text ?? string.Empty;
        AutomationId = $"logs-line-{ordinal}";
    }

    public int Ordinal { get; }

    public string Text { get; }

    public string AutomationId { get; }

    public override string ToString() => Text;
}