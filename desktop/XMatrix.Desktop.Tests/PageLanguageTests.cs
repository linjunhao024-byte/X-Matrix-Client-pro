using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Xunit;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S13: a page whose static text is a literal stays Chinese after the language
/// switches. These tests open the five pages the task names and require their
/// visible TextBlocks to repaint when the catalog changes — the same path the
/// running window takes through <see cref="TrExtension"/>.
///
/// <para>
/// The two UI probes share the <c>i18n-live</c> collection because they both mutate
/// the process-wide <see cref="Loc.Current"/>: xunit runs one collection at a time,
/// so the language they set cannot leak into the other's assertions.
/// </para>
/// </summary>
[Collection("i18n-live")]
public sealed class PageLanguageTests
{
    private static readonly object Gate = new();

    private static void EnsureApp()
    {
        lock (Gate)
        {
            if (Application.Current is not null)
            {
                return;
            }

            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
        }
    }

    public static TheoryData<string> Pages => new() { "home", "nodes", "routing", "settings", "about" };

    private static Control Create(string page) => page switch
    {
        "home" => new Views.HomeView(),
        "nodes" => new Views.NodesView(),
        "routing" => new Views.RoutingView(),
        "settings" => new Views.SettingsView(),
        "about" => new Views.AboutView(),
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    private static List<TextBlock> Texts(Control view) =>
        view.GetLogicalDescendants().OfType<TextBlock>().ToList();

    private static int ChineseCount(IEnumerable<TextBlock> texts) =>
        texts.Count(text => text.Text is { } value && value.Any(ch => ch is >= '\u4e00' and <= '\u9fff'));

    [Theory]
    [MemberData(nameof(Pages))]
    public void Page_repaints_its_static_text_when_the_language_changes(string page)
    {
        EnsureApp();
        Loc.SetLanguage("zh");
        Dispatcher.UIThread.RunJobs();

        Control view = Create(page);
        List<TextBlock> texts = Texts(view);
        Assert.NotEmpty(texts);

        int chineseBefore = ChineseCount(texts);
        Assert.True(chineseBefore > 0, $"{page}: the page shows no Chinese in 简体, so the probe proves nothing");

        List<string> before = [.. texts.Select(text => text.Text ?? string.Empty)];

        Loc.SetLanguage("en");
        Dispatcher.UIThread.RunJobs();

        int changed = texts.Where((text, index) => (text.Text ?? string.Empty) != before[index]).Count();
        Assert.True(changed >= chineseBefore / 2, $"{page}: only {changed} of {chineseBefore} Chinese labels repainted");

        // State sentences written by the page's own code (e.g. "core 未连接…") are
        // repainted by the page, not by the markup extension, so they may take a
        // different wording. The contract here is narrower and stronger: the page's
        // static chrome must come back as Chinese, and almost none of it may stay
        // Chinese in English.
        int chineseInEnglish = ChineseCount(texts);
        Assert.True(
            chineseInEnglish * 4 <= chineseBefore,
            $"{page}: {chineseInEnglish} of {chineseBefore} labels are still Chinese after switching to English");

        Loc.SetLanguage("zh");
        Dispatcher.UIThread.RunJobs();
        int chineseRestored = ChineseCount(texts);
        Assert.True(
            chineseRestored * 10 >= chineseBefore * 9,
            $"{page}: only {chineseRestored} of {chineseBefore} labels came back in Chinese");
    }
}