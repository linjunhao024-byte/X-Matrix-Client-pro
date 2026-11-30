namespace XMatrix.Desktop.Services;

/// <summary>One node as the core's <c>POST /node/list_nodes</c> named it.</summary>
public sealed record TrayNodeEntry(string Id, string Name);

/// <summary>
/// One row of the tray's 「节点」 submenu after the cap: the display name and
/// whether the core's <c>/status.node_id</c> points at it.
/// </summary>
public sealed record TrayNodeRow(string Id, string Name, bool Checked);

/// <summary>
/// The submenu shape derived from the core's node list: <see cref="Rows"/> is
/// what the tray may show (at most <see cref="TrayNodeMenuBuilder.Limit"/>), and
/// <see cref="Hidden"/> says how many nodes did not fit. The tray draws one
/// 「还有 N 个…」 entry for those instead of silently dropping them.
/// </summary>
public sealed record TrayNodeMenu(IReadOnlyList<TrayNodeRow> Rows, int Hidden)
{
    /// <summary>How many nodes the submenu actually lists.</summary>
    public int Shown => Rows.Count;

    /// <summary>How many nodes the core reported in total.</summary>
    public int Total => Rows.Count + Hidden;
}

/// <summary>
/// Pure decision logic for the tray's node group. Kept out of
/// <see cref="TrayService"/> because the cap and the checked row are the two
/// rules worth testing: the tray itself cannot be instantiated in a test (it
/// needs the Windows shell).
///
/// <para>
/// The list is the core's answer every time the menu opens; this builder only
/// trims it and marks the row whose id matches <c>/status.node_id</c>. There is
/// no shell-side cache of "the active node" that could disagree with core.
/// </para>
/// </summary>
public static class TrayNodeMenuBuilder
{
    /// <summary>The tray lists at most this many nodes; the rest go behind 「还有 N 个…」.</summary>
    public const int Limit = 10;

    /// <summary>Build the submenu shape. Empty names fall back to the id.</summary>
    public static TrayNodeMenu Build(IReadOnlyList<TrayNodeEntry> nodes, string? currentNodeId)
    {
        var rows = new List<TrayNodeRow>(Math.Min(nodes.Count, Limit));
        for (int index = 0; index < nodes.Count && index < Limit; index++)
        {
            TrayNodeEntry node = nodes[index];
            string name = string.IsNullOrWhiteSpace(node.Name) ? node.Id : node.Name;
            rows.Add(new TrayNodeRow(node.Id, name, node.Id == currentNodeId));
        }

        int hidden = Math.Max(0, nodes.Count - Limit);
        return new TrayNodeMenu(rows, hidden);
    }

    /// <summary>The trailing entry for nodes 11..N.</summary>
    public static string MoreLabel(int hidden) => Loc.F("tray.more", hidden);

    /// <summary>
    /// The one row shown when the node list could not be read. The core's own
    /// sentence is appended verbatim — it is the answer to "why is this empty".
    /// </summary>
    public static string NodeErrorLabel(string coreSentence) => Loc.F("tray.nodesUnavailable", coreSentence);

    /// <summary>The same idea for a node click that failed after the menu was built.</summary>
    public static string SwitchErrorLabel(string message) => Loc.F("tray.switchFailed", message);
}