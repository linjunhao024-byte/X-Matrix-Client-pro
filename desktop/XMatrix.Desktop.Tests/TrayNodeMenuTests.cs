using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S12: the tray's 「节点」 group is a view of the core's node list, capped at
/// ten rows with a 「还有 N 个…」 filler and a radio mark on the row whose id is
/// the core's current <c>/status.node_id</c>. All three rules are pure, so they
/// are checked here; the tray itself needs the Windows shell and cannot be.
/// </summary>
public sealed class TrayNodeMenuTests
{
    private static List<TrayNodeEntry> Nodes(int count)
        => Enumerable.Range(1, count).Select(i => new TrayNodeEntry($"n{i}", $"节点 {i}")).ToList();

    [Fact]
    public void The_cap_is_ten()
    {
        Assert.Equal(10, TrayNodeMenuBuilder.Limit);
    }

    [Fact]
    public void Twelve_nodes_show_ten_and_count_the_rest()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(12), null);

        Assert.Equal(10, menu.Shown);
        Assert.Equal(2, menu.Hidden);
        Assert.Equal(12, menu.Total);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"节点 {i}"), menu.Rows.Select(r => r.Name));
        Assert.Equal("还有 2 个…", TrayNodeMenuBuilder.MoreLabel(menu.Hidden));
    }

    [Fact]
    public void Exactly_ten_nodes_have_nothing_hidden()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(10), null);

        Assert.Equal(10, menu.Shown);
        Assert.Equal(0, menu.Hidden);
        Assert.Equal(10, menu.Total);
    }

    [Fact]
    public void Fewer_than_ten_nodes_are_all_listed()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(3), "n2");

        Assert.Equal(3, menu.Shown);
        Assert.Equal(0, menu.Hidden);
        Assert.Single(menu.Rows, row => row.Checked);
    }

    [Fact]
    public void Only_the_cores_current_node_is_marked()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(3), "n2");

        Assert.Equal("n2", Assert.Single(menu.Rows, row => row.Checked).Id);
    }

    [Fact]
    public void Without_a_current_node_nothing_is_marked()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(3), null);

        Assert.DoesNotContain(menu.Rows, row => row.Checked);
    }

    [Fact]
    public void The_marked_row_can_be_past_the_cap_and_then_it_is_not_shown()
    {
        // /status.node_id points at node 12, which the tray never lists. Nothing
        // on screen may pretend node 1 is the running one.
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(Nodes(12), "n12");

        Assert.DoesNotContain(menu.Rows, row => row.Checked);
        Assert.Equal(2, menu.Hidden);
    }

    [Fact]
    public void An_empty_node_list_is_empty_and_hides_nothing()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build([], "n1");

        Assert.Empty(menu.Rows);
        Assert.Equal(0, menu.Hidden);
        Assert.Equal(0, menu.Total);
    }

    [Fact]
    public void A_blank_name_falls_back_to_the_id()
    {
        TrayNodeMenu menu = TrayNodeMenuBuilder.Build(
            [new TrayNodeEntry("node-7", "   ")],
            "node-7");

        TrayNodeRow row = Assert.Single(menu.Rows);
        Assert.Equal("node-7", row.Name);
        Assert.True(row.Checked);
    }

    [Fact]
    public void The_error_row_keeps_the_cores_own_sentence()
    {
        Assert.Equal(
            "拿不到节点列表：core 未连接",
            TrayNodeMenuBuilder.NodeErrorLabel("core 未连接"));
        Assert.Equal(
            "切换节点失败：node/engine_apply 失败：节点不在了",
            TrayNodeMenuBuilder.SwitchErrorLabel("node/engine_apply 失败：节点不在了"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(37)]
    public void The_more_label_counts_the_hidden_nodes(int hidden)
    {
        Assert.Equal($"还有 {hidden} 个…", TrayNodeMenuBuilder.MoreLabel(hidden));
    }
}