using XMatrix.Desktop.Models;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S10: the pure half of the routing page's two new choices — the process
/// picker's local filter and the action's group words/dropdown. Both are plain
/// functions so they can be checked without a window or a core.
///
/// The distinctions these tests pin down are the ones a careless version loses:
/// an unread group list is not "the group was deleted", a dangling group id is
/// not "策略组", and a capped process list still counts what it is not showing.
/// </summary>
public sealed class RoutingChoiceTests
{
    private static ProcessInfo Process(string name, params int[] pids) => new()
    {
        Name = name,
        Pids = [.. pids],
    };

    private static List<ProcessInfo> Sample() =>
    [
        Process("chrome.exe", 1204, 3310),
        Process("explorer.exe", 880),
        Process("Where.exe", 42),
        Process("svchost.exe", 900, 901, 902),
    ];

    // ---- process filter -------------------------------------------------

    [Fact]
    public void Empty_query_keeps_every_process_in_the_cores_order()
    {
        ProcessFilterResult result = RoutingProcesses.Filter(Sample(), null);

        Assert.Equal(4, result.Total);
        Assert.Equal(
            ["chrome.exe", "explorer.exe", "Where.exe", "svchost.exe"],
            result.Rows.Select(row => row.Name));
        Assert.Equal([1, 2, 3, 4], result.Rows.Select(row => row.Ordinal));
    }

    [Theory]
    [InlineData("chr", new[] { "chrome.exe" })]
    [InlineData("CHRO", new[] { "chrome.exe" })]
    [InlineData("  explorer  ", new[] { "explorer.exe" })]
    [InlineData("exp", new[] { "explorer.exe" })]
    [InlineData("where", new[] { "Where.exe" })]
    public void Query_is_a_case_insensitive_substring(string query, string[] expected)
    {
        ProcessFilterResult result = RoutingProcesses.Filter(Sample(), query);

        Assert.Equal(expected, result.Rows.Select(row => row.Name));
        Assert.Equal(expected.Length, result.Total);
    }

    [Fact]
    public void A_row_says_its_pid_count_and_carries_its_ordinal_as_the_uia_id()
    {
        ProcessOption chrome = RoutingProcesses.Filter(Sample(), "chrome").Rows[0];

        Assert.Equal(2, chrome.PidCount);
        Assert.Equal("chrome.exe · 2 个进程", chrome.RowText);
        Assert.Equal("process-row-1", chrome.AutomationId);
        Assert.Equal(chrome.RowText, chrome.ToString());
    }

    [Fact]
    public void No_match_is_an_empty_list_and_a_zero_total()
    {
        ProcessFilterResult result = RoutingProcesses.Filter(Sample(), "zzzznosuchprocess");

        Assert.Empty(result.Rows);
        Assert.Equal(0, result.Total);
    }

    [Fact]
    public void The_cap_shows_two_hundred_rows_but_counts_the_true_matches()
    {
        var many = new List<ProcessInfo>();
        for (int i = 1; i <= 250; i++)
        {
            many.Add(Process($"proc{i:D3}.exe", i));
        }

        ProcessFilterResult result = RoutingProcesses.Filter(many, "proc");

        Assert.Equal(RoutingProcesses.MaxRows, result.Rows.Count);
        Assert.Equal(250, result.Total);
        Assert.Equal(1, result.Rows[0].Ordinal);
        Assert.Equal("process-row-200", result.Rows[^1].AutomationId);
        Assert.Equal("proc200.exe", result.Rows[^1].Name);
    }

    [Fact]
    public void The_cap_does_not_hide_non_matches_from_the_total()
    {
        var many = new List<ProcessInfo>();
        for (int i = 1; i <= 230; i++)
        {
            many.Add(Process(i % 2 == 0 ? $"hit{i:D3}.exe" : $"miss{i:D3}.exe", i));
        }

        ProcessFilterResult result = RoutingProcesses.Filter(many, "hit");

        Assert.Equal(115, result.Total);
        Assert.Equal(115, result.Rows.Count);
    }

    // ---- action words ---------------------------------------------------

    [Fact]
    public void Non_group_actions_keep_their_plain_labels()
    {
        Assert.Equal("代理", RoutingActions.ActionText(new RuleAction { Kind = "proxy" }, true, null));
        Assert.Equal("直连", RoutingActions.ActionText(new RuleAction { Kind = "direct" }, false, null));
        Assert.Equal("拦截", RoutingActions.ActionText(new RuleAction { Kind = "block" }, true, null));
    }

    [Fact]
    public void A_known_group_is_named_not_printed_as_an_id()
    {
        var names = new Dictionary<string, string> { ["g-home"] = "家里" };

        string text = RoutingActions.ActionText(
            new RuleAction { Kind = "group", GroupId = "g-home" }, true, names);

        Assert.Equal("策略组「家里」", text);
    }

    [Fact]
    public void A_dangling_group_id_says_it_no_longer_exists()
    {
        var names = new Dictionary<string, string> { ["g-home"] = "家里" };

        string text = RoutingActions.ActionText(
            new RuleAction { Kind = "group", GroupId = "group-gone" }, true, names);

        Assert.Equal("组 group-gone（已不存在）", text);
        // Never the bare word: that hides which group the rule wanted.
        Assert.DoesNotContain("策略组", text);
    }

    [Fact]
    public void An_unread_group_list_is_not_a_deleted_group()
    {
        string text = RoutingActions.ActionText(
            new RuleAction { Kind = "group", GroupId = "g-home" }, false, null);

        Assert.Equal("组 g-home（这次没读到组列表）", text);
        Assert.DoesNotContain("已不存在", text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_group_action_without_an_id_is_called_out(string? id)
    {
        string text = RoutingActions.ActionText(
            new RuleAction { Kind = "group", GroupId = id }, true, new Dictionary<string, string>());

        Assert.Equal("策略组（这条规则没带组 id）", text);
    }

    [Fact]
    public void A_test_result_prints_the_resolved_action_when_given_one()
    {
        var result = new RuleTestResult
        {
            Rule = "P10-GROUP",
            Action = new RuleAction { Kind = "group", GroupId = "g-home" },
        };

        Assert.Contains("策略组「家里」", result.Describe("策略组「家里」"));
        Assert.Contains("策略组 g-home", result.Describe());
    }

    // ---- group dropdown -------------------------------------------------

    private static List<ProxyGroup> Groups() =>
    [
        new() { Id = "g-home", Name = "家里" },
        new() { Id = "g-work", Name = "公司" },
    ];

    [Fact]
    public void Options_show_names_and_carry_ids_in_the_cores_order()
    {
        List<GroupOption> options = RoutingActions.BuildOptions(true, Groups(), null);

        Assert.Equal(["家里", "公司"], options.Select(option => option.ToString()));
        Assert.Equal(["g-home", "g-work"], options.Select(option => option.Id));
    }

    [Fact]
    public void An_unknown_list_offers_nothing_except_the_id_to_keep()
    {
        Assert.Empty(RoutingActions.BuildOptions(false, Groups(), null));

        List<GroupOption> kept = RoutingActions.BuildOptions(false, Groups(), "g-home");

        GroupOption only = Assert.Single(kept);
        Assert.Equal("g-home", only.Id);
        Assert.Equal("组 g-home（这次没读到组列表）", only.Name);
    }

    [Fact]
    public void A_dangling_id_is_kept_as_a_selectable_option_so_saving_preserves_it()
    {
        List<GroupOption> options = RoutingActions.BuildOptions(true, Groups(), "group-gone");

        Assert.Equal(3, options.Count);
        Assert.Equal("组 group-gone（已不存在）", options[^1].Name);
        Assert.Equal("group-gone", options[^1].Id);
    }

    [Fact]
    public void A_keep_id_already_in_the_list_is_not_duplicated()
    {
        List<GroupOption> options = RoutingActions.BuildOptions(true, Groups(), "g-work");

        Assert.Equal(2, options.Count);
        Assert.Equal(1, options.Count(option => option.Id == "g-work"));
    }

    // ---- matcher catalogue ----------------------------------------------

    [Fact]
    public void The_process_matcher_sends_the_wire_name_process_name()
    {
        Assert.Equal("process_name", RoutingMatchers.ProcessKind);

        MatcherKind process = RoutingMatchers.Find(RoutingMatchers.ProcessKind);
        Assert.Equal("process_name", process.Kind);
        Assert.Equal("进程", process.Label);
    }

    [Fact]
    public void The_other_nine_matchers_are_untouched()
    {
        Assert.Equal(10, RoutingMatchers.All.Length);
        Assert.Equal(
            [
                "domain_suffix", "domain_keyword", "domain_full", "domain_regex",
                "geosite", "ip_cidr", "geoip", "port", "process_name", "rule_set",
            ],
            RoutingMatchers.All.Select(matcher => matcher.Kind));
        Assert.Equal("域名后缀", RoutingMatchers.LabelOf("domain_suffix"));
        Assert.Equal("端口", RoutingMatchers.LabelOf("port"));
    }
}